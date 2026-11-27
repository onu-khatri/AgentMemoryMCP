using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Discovers candidate test methods (xUnit/NUnit/MSTest) that reference a symbol, and
/// returns Roslyn compilation diagnostics by project. Does not run tests or builds.
/// </summary>
public sealed class TestDiscoveryService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    private static readonly HashSet<string> TestAttributes = new(StringComparer.Ordinal)
    {
        "Fact", "Theory", "Test", "TestCase", "TestMethod"
    };

    public async Task<RelatedTestsDto> FindTestsAsync(string symbolKey, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var symbol = await ResolveSymbolAsync(solution, symbolKey, ct);
        if (symbol is null)
            return new RelatedTestsDto(symbolKey, symbolKey, [], [$"symbol '{symbolKey}' not resolvable"]);

        var tests = new List<RelatedTestDto>();
        var warnings = new List<string>();

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;

            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var isTest = method.AttributeLists
                    .SelectMany(a => a.Attributes)
                    .Any(a => TestAttributes.Contains(a.Name.ToString()));
                if (!isTest)
                    continue;

                // Does the test method reference the symbol (by name)?
                var referencesSymbol = method.DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Any(id => id.Identifier.Text.Equals(symbol.Name, StringComparison.Ordinal));

                if (!referencesSymbol)
                    continue;

                var classDecl = method.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
                var span = method.GetLocation().GetMappedLineSpan();
                tests.Add(new RelatedTestDto(
                    method.Identifier.Text,
                    classDecl?.Identifier.Text ?? "<unknown>",
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    DetectFramework(method),
                    EvidenceKind.Inferred,
                    "related test (not guaranteed coverage)"));
            }
        }

        if (tests.Count == 0)
            warnings.Add("no related tests found");

        return new RelatedTestsDto(
            symbol.GetDocumentationCommentId() ?? symbol.Name,
            symbol.ToDisplayString(),
            tests,
            warnings);
    }

    public Task<CompilationDiagnosticsDto> GetDiagnosticsAsync(string? projectFilter, CancellationToken ct) =>
        GetDiagnosticsAsync(projectFilter, includeWarnings: true, limit: int.MaxValue, offset: 0, ct);

    public async Task<CompilationDiagnosticsDto> GetDiagnosticsAsync(
        string? projectFilter, bool includeWarnings, int limit, int offset, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var diagnostics = new List<CompilationDiagnosticDto>();
        var warnings = new List<string>();

        foreach (var project in solution.Projects)
        {
            ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && !project.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation is null)
                continue;

            foreach (var diagnostic in compilation.GetDiagnostics(ct))
            {
                if (diagnostic.Severity == DiagnosticSeverity.Warning && !includeWarnings)
                    continue;
                if (diagnostic.Severity is not (DiagnosticSeverity.Error or DiagnosticSeverity.Warning))
                    continue;

                var location = diagnostic.Location;
                var span = location.IsInSource ? location.GetMappedLineSpan() : default;
                diagnostics.Add(new CompilationDiagnosticDto(
                    diagnostic.Id,
                    diagnostic.Severity.ToString(),
                    diagnostic.GetMessage(),
                    project.Name,
                    span.Path ?? string.Empty,
                    span.IsValid ? span.StartLinePosition.Line + 1 : 0,
                    span.IsValid ? span.StartLinePosition.Character + 1 : 0));
            }
        }

        var ordered = diagnostics
            .DistinctBy(d => (d.Id, d.Message, d.Project, d.File, d.Line, d.Column))
            .OrderBy(d => d.Severity, StringComparer.Ordinal)
            .ThenBy(d => d.Project, StringComparer.Ordinal)
            .ThenBy(d => d.Line)
            .ToList();

        var limitClamped = Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000);
        var offsetClamped = Math.Max(0, offset);
        var page = ordered.Skip(offsetClamped).Take(limitClamped).ToList();

        var infraIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CS0009", "CS1704", "CS0012", "CS0518", "CS1705", "CS1701"
        };
        var summary = new CompilationDiagnosticsSummaryDto(
            ordered.Count(d => d.Severity == "Error"),
            ordered.Count(d => d.Severity == "Warning"),
            ordered.Count(d => d.Severity == "Error" && infraIds.Contains(d.Id)),
            ordered.Where(d => d.Severity == "Error").GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.Count()),
            ordered.Where(d => d.Severity == "Error").GroupBy(d => d.Project).ToDictionary(g => g.Key, g => g.Count()));

        return new CompilationDiagnosticsDto(page, warnings) { Summary = summary };
    }

    private static string DetectFramework(MethodDeclarationSyntax method)
    {
        var attributes = method.AttributeLists.SelectMany(a => a.Attributes).Select(a => a.Name.ToString()).ToHashSet(StringComparer.Ordinal);
        if (attributes.Contains("Fact") || attributes.Contains("Theory"))
            return "xunit";
        if (attributes.Contains("Test") || attributes.Contains("TestCase"))
            return "nunit";
        if (attributes.Contains("TestMethod"))
            return "mstest";
        return "unknown";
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
                if (candidate.GetDocumentationCommentId() == symbolKey
                    || candidate.ToDisplayString() == symbolKey
                    || candidate.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) == symbolKey)
                    return candidate;
            }
            var byName = compilation.GetSymbolsWithName(n => n == symbolKey, SymbolFilter.TypeAndMember).FirstOrDefault();
            if (byName is not null)
                return byName;
        }
        return null;
    }
}