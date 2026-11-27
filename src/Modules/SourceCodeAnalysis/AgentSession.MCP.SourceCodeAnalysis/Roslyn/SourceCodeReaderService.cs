using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Read-only source retrieval: symbol declaration/body, file line ranges, and literal text search.
/// All access is scoped to <see cref="TargetAppOptions.SolutionRoot"/>.
/// </summary>
public sealed class SourceCodeReaderService(IOptions<TargetAppOptions> options, SolutionWorkspace workspace)
{
    private readonly TargetAppOptions _options = options.Value;
    private readonly SolutionWorkspace _workspace = workspace;

    public async Task<FileContentDto?> GetSourceCodeAsync(string symbolKey, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var symbol = await ResolveSymbolAsync(solution, symbolKey, ct);
        if (symbol is null)
            return null;

        var syntaxRef = symbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef is null)
            return null;

        var tree = syntaxRef.SyntaxTree;
        var text = tree.GetText(ct);
        var span = tree.GetLineSpan(syntaxRef.Span);
        var startLine = span.StartLinePosition.Line + 1;
        var endLine = span.EndLinePosition.Line + 1;

        return ReadLines(tree.FilePath, startLine, endLine, text);
    }

    public async Task<FileContentDto?> GetFileContentAsync(string file, int startLine, int endLine, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var document = FindDocument(solution, file);
        if (document is null)
            return null;

        var text = await document.GetTextAsync(ct);
        return ReadLines(document.FilePath, startLine, endLine, text);
    }

    public Task<IReadOnlyList<TextSearchHitDto>> SearchCodeTextAsync(
        string text, string? projectFilter, string? fileFilter, int limit, CancellationToken ct) =>
        SearchCodeTextAsync(text, projectFilter, fileFilter, caseSensitive: false, limit, offset: 0, ct);

    public Task<IReadOnlyList<TextSearchHitDto>> SearchCodeTextAsync(
        string text, string? projectFilter, string? fileFilter, bool caseSensitive, int limit, int offset,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(text))
            return Task.FromResult<IReadOnlyList<TextSearchHitDto>>([]);

        var limitClamped = Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000);
        var offsetClamped = Math.Max(0, offset);
        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var fileMatcher = FileFilterMatcher.Create(fileFilter);
        var hits = new List<TextSearchHitDto>();
        var matched = 0;

        foreach (var file in _workspace.EnumerateSourceFiles())
        {
            ct.ThrowIfCancellationRequested();

            if (fileMatcher is not null && !fileMatcher.IsMatch(file))
                continue;

            if (!string.IsNullOrWhiteSpace(projectFilter))
            {
                var projectName = _workspace.GetProjectNameForFile(file);
                if (projectName is null || !projectName.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            string content;
            try
            {
                content = File.ReadAllText(file);
            }
            catch
            {
                continue;
            }

            var idx = 0;
            while ((idx = content.IndexOf(text, idx, comparison)) >= 0)
            {
                if (matched++ < offsetClamped)
                {
                    idx += Math.Max(1, text.Length);
                    continue;
                }

                var hit = GetHit(content, idx);
                hits.Add(new TextSearchHitDto(file, hit.Line + 1, hit.Column + 1, hit.LineText, null)
                {
                    Project = _workspace.GetProjectNameForFile(file)
                });
                if (hits.Count >= limitClamped)
                    return Task.FromResult<IReadOnlyList<TextSearchHitDto>>(hits);
                idx += Math.Max(1, text.Length);
            }
        }

        return Task.FromResult<IReadOnlyList<TextSearchHitDto>>(hits);
    }

    private static (int Line, int Column, string LineText) GetHit(string content, int index)
    {
        var lineStart = content.LastIndexOf('\n', index - 1) + 1;
        var lineEnd = content.IndexOf('\n', index);
        if (lineEnd < 0)
            lineEnd = content.Length;

        var line = 0;
        for (var i = 0; i < lineStart; i++)
            if (content[i] == '\n')
                line++;

        return (line, index - lineStart, content[lineStart..lineEnd].Trim());
    }

    private static Document? FindDocument(Solution solution, string file)
    {
        var normalized = file.Replace('\\', '/');
        return solution.Projects.SelectMany(p => p.Documents)
            .FirstOrDefault(d => d.FilePath is not null &&
                (d.FilePath.Replace('\\', '/').EndsWith(normalized, StringComparison.OrdinalIgnoreCase)
                 || d.FilePath.Replace('\\', '/').Equals(normalized, StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task<ISymbol?> ResolveSymbolAsync(Solution solution, string symbolKey, CancellationToken ct)
    {
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(ct);
            if (compilation is null)
                continue;

            foreach (var candidate in compilation.GetSymbolsWithName(_ => true, SymbolFilter.TypeAndMember))
            {
                if (candidate.GetDocumentationCommentId() == symbolKey)
                    return candidate;
            }

            var byName = compilation.GetSymbolsWithName(n => n == symbolKey, SymbolFilter.TypeAndMember).FirstOrDefault();
            if (byName is not null)
                return byName;
        }

        return null;
    }

    private static FileContentDto ReadLines(string? filePath, int startLine, int endLine, SourceText text)
    {
        var total = text.Lines.Count;
        var start = Math.Clamp(startLine <= 0 ? 1 : startLine, 1, total);
        var end = endLine <= 0 ? total : Math.Clamp(endLine, start, total);

        var lines = new List<string>();
        for (var i = start; i <= end; i++)
            lines.Add(text.Lines[i - 1].ToString());

        var truncated = end < total;
        var fullText = text.ToString();
        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullText))).ToLowerInvariant();

        return new FileContentDto(
            filePath ?? string.Empty,
            start,
            end,
            lines,
            truncated)
        {
            TotalLines = total,
            NextStartLine = truncated ? end + 1 : null,
            Sha256 = sha
        };
    }

    private sealed class FileFilterMatcher
    {
        private readonly string? _substring;
        private readonly Regex? _regex;

        private FileFilterMatcher(string? substring, Regex? regex)
        {
            _substring = substring;
            _regex = regex;
        }

        public static FileFilterMatcher? Create(string? filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return null;

            var normalized = filter.Replace('\\', '/').Trim();
            if (!normalized.Contains('*') && !normalized.Contains('?'))
                return new FileFilterMatcher(normalized, null);

            var escaped = Regex.Escape(normalized)
                .Replace(@"\*\*", ".*", StringComparison.Ordinal)
                .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
                .Replace(@"\?", ".", StringComparison.Ordinal);
            return new FileFilterMatcher(null, new Regex(escaped + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }

        public bool IsMatch(string file)
        {
            var normalized = file.Replace('\\', '/');
            if (_substring is not null)
                return normalized.Contains(_substring, StringComparison.OrdinalIgnoreCase);
            return _regex is not null && (_regex.IsMatch(normalized) || _regex.IsMatch(Path.GetFileName(normalized)));
        }
    }
}
