using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>Semantic (Roslyn) code search over the consumer's source, resolving the consumer's own symbols.</summary>
public sealed class CodeSearchService(
    IOptions<CodeSearchOptions> options,
    SolutionWorkspace workspace,
    SourceCodeReaderService sourceReader,
    TestDiscoveryService testDiscovery,
    IOptions<SourceCodeAnalysisOptions>? analysisOptions = null,
    AnalysisMemoryRegistry? memoryRegistry = null,
    SnapshotFragmentStore? fragments = null)
{
    private readonly CodeSearchOptions _options = options.Value;
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly SourceCodeReaderService _sourceReader = sourceReader;
    private readonly TestDiscoveryService _testDiscovery = testDiscovery;
    private readonly AnalysisMemoryRegistry? _memoryRegistry = memoryRegistry;
    private readonly SnapshotFragmentStore? _fragments = fragments;
    private readonly bool _fragmentsEnabled = analysisOptions?.Value.EnableSnapshotFragments ?? false;
    private readonly object _indexGate = new();
    private string? _indexSnapshot;
    private string? _indexProjectFilter;
    private IReadOnlyList<(ISymbol Symbol, Project Project)> _index = [];
    private string? _persistedSnapshot;
    private SymbolFragment? _persistedFragment;
    private bool _registered;

    public Task<IReadOnlyList<CodeSymbolInfoDto>> SearchSymbolsAsync(
        string query, string? kind, int limit, CancellationToken ct) =>
        SearchSymbolsAsync(query, kind, projectFilter: null, limit, offset: 0, ct);

    public async Task<IReadOnlyList<CodeSymbolInfoDto>> SearchSymbolsAsync(
        string query, string? kind, string? projectFilter, int limit, int offset, CancellationToken ct)
    {
        EnsureRegistered();
        if (_fragmentsEnabled && _fragments is { Enabled: true } && !_workspace.IsSnapshotLoaded)
        {
            var persisted = TryLoadPersistedSymbols();
            if (persisted is not null)
                return SearchPersisted(persisted, query, kind, projectFilter, limit, offset);
        }

        var index = await GetIndexAsync(projectFilter, ct);
        var limitClamped = Math.Clamp(limit <= 0 ? _options.MaxSearchResults : limit, 1, 1000);
        var offsetClamped = Math.Max(0, offset);
        var kindFilter = NormalizeKind(kind);
        var results = new List<CodeSymbolInfoDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = 0;

        foreach (var entry in index)
        {
            ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && !entry.Project.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!entry.Symbol.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            if (kindFilter is not null && GetKind(entry.Symbol) != kindFilter)
                continue;

            var key = entry.Symbol.GetDocumentationCommentId() ?? entry.Symbol.Name;
            if (!seen.Add(key))
                continue;
            if (skipped++ < offsetClamped)
                continue;

            results.Add(ToInfo(entry.Symbol, entry.Project));
            if (results.Count >= limitClamped)
                return results;
        }

        return results;
    }

    public async Task<SymbolFragment> BuildSymbolFragmentAsync(CancellationToken ct, string? snapshotId = null)
    {
        EnsureRegistered();
        var solution = await _workspace.GetSolutionAsync(ct);
        var entries = new List<SymbolFragmentEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var project in solution.Projects)
        {
            ct.ThrowIfCancellationRequested();
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation is null)
                continue;

            foreach (var symbol in compilation.GetSymbolsWithName(_ => true, SymbolFilter.TypeAndMember))
                Add(symbol, project);
            foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
            {
                foreach (var ctor in type.InstanceConstructors)
                    Add(ctor, project);
            }
        }

        return new SymbolFragment(snapshotId ?? _workspace.GetSnapshotId(), null, entries);

        void Add(ISymbol symbol, Project project)
        {
            var info = ToInfo(symbol, project);
            var key = info.DocumentationId ?? info.SymbolKey;
            if (!seen.Add(key))
                return;
            entries.Add(new SymbolFragmentEntry(
                info.Name,
                info.Kind,
                info.Namespace,
                info.ContainingType,
                info.Signature,
                info.Accessibility,
                info.Modifiers,
                info.File,
                info.Line,
                info.Column,
                info.SymbolKey,
                info.Project,
                info.Assembly,
                info.DocumentationId));
        }
    }

    public void ReleaseIndex()
    {
        lock (_indexGate)
        {
            _index = [];
            _indexSnapshot = null;
            _indexProjectFilter = null;
            _persistedFragment = null;
            _persistedSnapshot = null;
        }
    }

    private SymbolFragment? TryLoadPersistedSymbols()
    {
        var snapshot = _workspace.GetSnapshotId();
        lock (_indexGate)
        {
            if (_persistedFragment is not null && string.Equals(_persistedSnapshot, snapshot, StringComparison.Ordinal))
            {
                _memoryRegistry?.Touch("symbols");
                return _persistedFragment;
            }
        }

        var loaded = _fragments!.TryLoadSymbols(snapshot);
        if (loaded is not null)
        {
            lock (_indexGate)
            {
                _persistedSnapshot = snapshot;
                _persistedFragment = loaded;
            }
            _memoryRegistry?.Touch("symbols");
        }

        return loaded;
    }

    private IReadOnlyList<CodeSymbolInfoDto> SearchPersisted(
        SymbolFragment fragment, string query, string? kind, string? projectFilter, int limit, int offset)
    {
        var limitClamped = Math.Clamp(limit <= 0 ? _options.MaxSearchResults : limit, 1, 1000);
        var offsetClamped = Math.Max(0, offset);
        var kindFilter = NormalizeKind(kind);
        var results = new List<CodeSymbolInfoDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = 0;

        foreach (var entry in fragment.Symbols)
        {
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && !(entry.Project?.Contains(projectFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                continue;
            if (!entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            if (kindFilter is not null && !string.Equals(entry.Kind, kindFilter, StringComparison.Ordinal))
                continue;

            var key = entry.DocumentationId ?? entry.SymbolKey;
            if (!seen.Add(key))
                continue;
            if (skipped++ < offsetClamped)
                continue;

            results.Add(new CodeSymbolInfoDto(
                entry.Name,
                entry.Kind,
                entry.Namespace,
                entry.ContainingType,
                entry.Signature,
                entry.Accessibility,
                entry.Modifiers,
                entry.File,
                entry.Line,
                entry.Column,
                entry.SymbolKey)
            {
                Project = entry.Project,
                Assembly = entry.Assembly,
                MatchKind = "symbol",
                DocumentationId = entry.DocumentationId
            });

            if (results.Count >= limitClamped)
                break;
        }

        return results;
    }

    private void EnsureRegistered()
    {
        if (_registered || _memoryRegistry is null)
            return;
        _registered = true;
        _memoryRegistry.Register(
            "symbols",
            () =>
            {
                lock (_indexGate)
                    return _index.Count > 0 || _persistedFragment is not null;
            },
            () =>
            {
                lock (_indexGate)
                    return _index.Count * 256L + (_persistedFragment?.Symbols.Count ?? 0) * 256L;
            },
            ReleaseIndex);
    }


    private async Task<IReadOnlyList<(ISymbol Symbol, Project Project)>> GetIndexAsync(string? projectFilter, CancellationToken ct)
    {
        EnsureRegistered();
        var snapshot = _workspace.GetSnapshotId();
        lock (_indexGate)
        {
            if (_indexSnapshot == snapshot
                && string.Equals(_indexProjectFilter, projectFilter, StringComparison.OrdinalIgnoreCase))
            {
                _memoryRegistry?.Touch("symbols");
                return _index;
            }
        }

        var solution = await _workspace.GetSolutionAsync(ct);
        var entries = new List<(ISymbol Symbol, Project Project)>();
        foreach (var project in solution.Projects)
        {
            ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && !project.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation is null)
                continue;
            foreach (var symbol in compilation.GetSymbolsWithName(_ => true, SymbolFilter.TypeAndMember))
                entries.Add((symbol, project));
            foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
            {
                foreach (var ctor in type.InstanceConstructors)
                    entries.Add((ctor, project));
            }
        }

        lock (_indexGate)
        {
            _indexSnapshot = snapshot;
            _indexProjectFilter = projectFilter;
            _index = entries;
        }

        _memoryRegistry?.Touch("symbols");
        return entries;
    }

    public async Task<CodeSymbolTreeDto> GetSymbolTreeAsync(string symbolKey, int limit, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var resolution = await ResolveInternalAsync(symbolKey, ct);
        if (resolution.Symbol is null)
            return Empty(symbolKey, resolution.ErrorMessage ?? "symbol key not resolvable in current compilation");

        return await BuildTreeAsync(resolution.Symbol, solution, limit, ct);
    }

    public async Task<CodeSymbolResultDto> GetSymbolResultAsync(
        string? symbolKey, string? file, int line, bool includeSource, bool includeTests, int limit,
        CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        SymbolResolutionDto resolution;

        if (!string.IsNullOrWhiteSpace(symbolKey))
        {
            resolution = await ResolveSymbolAsync(symbolKey, ct);
        }
        else if (!string.IsNullOrWhiteSpace(file) && line > 0)
        {
            resolution = await ResolveSymbolAtDetailedAsync(file, line, ct);
        }
        else
        {
            return new CodeSymbolResultDto(
                Empty(symbolKey ?? file ?? string.Empty, "provide symbolKey or file + line"),
                new SymbolResolutionDto(AnalysisStatuses.Error, "input", null, [],
                    AnalysisErrorCodes.InvalidArgument, "provide symbolKey or file + line"),
                null,
                []);
        }

        if (resolution.Symbol is null)
        {
            return new CodeSymbolResultDto(
                Empty(symbolKey ?? file ?? string.Empty, resolution.ErrorMessage ?? "not found"),
                resolution,
                null,
                []);
        }

        var tree = await GetSymbolTreeAsync(resolution.Symbol.SymbolKey, limit, ct);
        FileContentDto? source = null;
        if (includeSource)
        {
            var id = resolution.Symbol.SymbolKey;
            if (!string.IsNullOrWhiteSpace(id))
                source = await _sourceReader.GetSourceCodeAsync(id, ct);
        }

        IReadOnlyList<RelatedTestDto> tests = [];
        if (includeTests)
        {
            var id = resolution.Symbol.SymbolKey;
            if (!string.IsNullOrWhiteSpace(id))
            {
                var related = await _testDiscovery.FindTestsAsync(id, ct);
                tests = related.Tests;
            }
        }

        return new CodeSymbolResultDto(tree, resolution, source, tests);
    }

    public async Task<CodeSymbolInfoDto?> ResolveSymbolAtAsync(string file, int line, CancellationToken ct)
    {
        var resolution = await ResolveSymbolAtDetailedAsync(file, line, ct);
        return resolution.Symbol;
    }

    public async Task<SymbolResolutionDto> ResolveSymbolAtDetailedAsync(string file, int line, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var normalized = file.Replace('\\', '/');
        var documents = solution.Projects.SelectMany(p => p.Documents)
            .Where(d => d.FilePath is not null && (
                d.FilePath.Replace('\\', '/').EndsWith(normalized, StringComparison.OrdinalIgnoreCase)
                || d.FilePath.Replace('\\', '/').Equals(normalized, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (documents.Count == 0)
            return NotFound(file, AnalysisErrorCodes.InvalidPath, $"file '{file}' is not in the loaded solution");
        if (documents.Count > 1)
            return new SymbolResolutionDto(AnalysisStatuses.Error, "file", null, [],
                AnalysisErrorCodes.InvalidPath, $"file suffix '{file}' is ambiguous");

        var document = documents[0];
        var text = await document.GetTextAsync(ct);
        var lineIndex = Math.Clamp(line - 1, 0, Math.Max(0, text.Lines.Count - 1));
        var position = text.Lines.GetPosition(new LinePosition(lineIndex, 0));
        var model = await document.GetSemanticModelAsync(ct);
        if (model is null)
            return NotFound(file, AnalysisErrorCodes.AnalysisDegraded, "semantic model unavailable");

        var root = await document.GetSyntaxRootAsync(ct);
        if (root is null)
            return NotFound(file, AnalysisErrorCodes.AnalysisDegraded, "syntax root unavailable");

        ISymbol? symbol = null;
        var token = root.FindToken(position);
        for (var node = token.Parent; node is not null; node = node.Parent)
        {
            symbol = model.GetDeclaredSymbol(node) ?? model.GetSymbolInfo(node).Symbol;
            if (symbol is not null)
                break;
        }

        if (symbol is null)
            return NotFound($"{file}:{line}", AnalysisErrorCodes.SymbolNotFound, "no symbol at this position");

        return Resolved(symbol, "file+line", document.Project);
    }

    public async Task<SymbolResolutionDto> ResolveSymbolAsync(string symbolKey, CancellationToken ct)
    {
        var match = await ResolveInternalAsync(symbolKey, ct);
        if (match.Symbol is null)
            return match.Candidates.Count > 1
                ? new SymbolResolutionDto(
                    AnalysisStatuses.NotFound,
                    "ambiguous",
                    null,
                    match.Candidates.Take(20).Select(c => ToInfo(c.Symbol, c.Project)).ToList(),
                    AnalysisErrorCodes.AmbiguousSymbol,
                    match.ErrorMessage)
                : NotFound(symbolKey, match.ErrorCode ?? AnalysisErrorCodes.SymbolNotFound,
                    match.ErrorMessage ?? $"symbol '{symbolKey}' not found");

        return Resolved(match.Symbol, "symbol", match.Project);
    }

    private async Task<ResolvedSymbol> ResolveInternalAsync(string symbolKey, CancellationToken ct)
    {
        var key = symbolKey.Trim();
        var index = await GetIndexAsync(projectFilter: null, ct);
        var candidates = index.Where(entry => Matches(entry.Symbol, key)).ToList();

        var distinct = candidates
            .GroupBy(c => c.Symbol.GetDocumentationCommentId() ?? c.Symbol.ToDisplayString())
            .Select(g => g.First())
            .ToList();

        if (distinct.Count == 0)
            return new ResolvedSymbol(null, null, [], AnalysisErrorCodes.SymbolNotFound,
                $"symbol '{key}' not found");

        if (distinct.Count > 1)
            return new ResolvedSymbol(null, null, distinct, AnalysisErrorCodes.AmbiguousSymbol,
                $"symbol '{key}' matches {distinct.Count} candidates; provide a documentation id or full signature");

        return new ResolvedSymbol(distinct[0].Symbol, distinct[0].Project, distinct, null, null);
    }

    // ---- symbol tree ----

    private async Task<CodeSymbolTreeDto> BuildTreeAsync(
        ISymbol symbol, Solution solution, int limit, CancellationToken ct)
    {
        var limitClamped = Math.Clamp(limit <= 0 ? _options.MaxReferences : limit, 1, 10000);
        var project = FindProject(solution, symbol);

        var references = (await SymbolFinder.FindReferencesAsync(symbol, solution, ct))
            .SelectMany(r => r.Locations)
            .Where(l => l.Location.IsInSource)
            .Select(l => ToLocation(l.Location))
            .Where(l => l is not null).Cast<CodeLocationDto>()
            .Take(limitClamped).ToList();

        var implementations = (await SymbolFinder.FindImplementationsAsync(symbol, solution, null, ct))
            .Select(ToSymbolLocation).Where(l => l is not null).Cast<CodeLocationDto>()
            .Take(limitClamped).ToList();

        var overrides = (await SymbolFinder.FindOverridesAsync(symbol, solution, null, ct))
            .Select(ToSymbolLocation).Where(l => l is not null).Cast<CodeLocationDto>()
            .Take(limitClamped).ToList();

        var derivedTypes = symbol is INamedTypeSymbol nt
            ? (await SymbolFinder.FindDerivedClassesAsync(nt, solution, null, ct))
                .Select(ToSymbolLocation).Where(l => l is not null).Cast<CodeLocationDto>()
                .Take(limitClamped).ToList()
            : [];

        var callers = (await SymbolFinder.FindCallersAsync(symbol, solution, ct))
            .Select(ToCaller).Where(c => c is not null).Cast<CodeCallerDto>()
            .Take(limitClamped).ToList();

        var callees = symbol.DeclaringSyntaxReferences.Length > 0
            ? await GetCalleesAsync(symbol, solution, limitClamped, ct)
            : [];

        var baseTypes = symbol is INamedTypeSymbol n2 && n2.BaseType is not null
            ? new[] { n2.BaseType.ToDisplayString() }
            : [];

        var interfaces = symbol is INamedTypeSymbol n3
            ? n3.AllInterfaces.Select(i => i.ToDisplayString()).Take(limitClamped).ToArray()
            : [];

        var partialDeclarations = symbol.DeclaringSyntaxReferences
            .Select(r => ToLocation(r.SyntaxTree.GetRoot().FindNode(r.Span).GetLocation()))
            .Where(l => l is not null).Cast<CodeLocationDto>().ToList();

        var warnings = new List<string>();
        if (references.Count >= limitClamped) warnings.Add("references truncated at limit");
        if (callers.Count >= limitClamped) warnings.Add("callers truncated at limit");

        return new CodeSymbolTreeDto(
            ToInfo(symbol, project), ToSymbolLocation(symbol), references, implementations,
            overrides, derivedTypes, callers, callees, baseTypes, interfaces, partialDeclarations, warnings);
    }

    private async Task<IReadOnlyList<CodeLocationDto>> GetCalleesAsync(
        ISymbol symbol, Solution solution, int limit, CancellationToken ct)
    {
        var result = new List<CodeLocationDto>();
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        foreach (var syntaxRef in symbol.DeclaringSyntaxReferences)
        {
            var node = syntaxRef.GetSyntax();
            Compilation? compilation = null;
            foreach (var candidateProject in solution.Projects)
            {
                var candidateCompilation = await _workspace.GetCompilationAsync(candidateProject, ct);
                if (candidateCompilation is not null && candidateCompilation.SyntaxTrees.Contains(syntaxRef.SyntaxTree))
                {
                    compilation = candidateCompilation;
                    break;
                }
            }
            if (compilation is null)
                continue;
            var model = compilation.GetSemanticModel(syntaxRef.SyntaxTree);

            foreach (var expr in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var target = model.GetSymbolInfo(expr).Symbol ?? model.GetSymbolInfo(expr).CandidateSymbols.FirstOrDefault();
                if (target is null || !target.Locations.Any(l => l.IsInSource) || !seen.Add(target))
                    continue;
                var loc = ToSymbolLocation(target);
                if (loc is not null) result.Add(loc);
                if (result.Count >= limit) return result;
            }

            foreach (var creation in node.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                var target = model.GetSymbolInfo(creation).Symbol as IMethodSymbol;
                if (target is null || !target.Locations.Any(l => l.IsInSource) || !seen.Add(target))
                    continue;
                var loc = ToSymbolLocation(target);
                if (loc is not null) result.Add(loc);
                if (result.Count >= limit) return result;
            }
        }

        return result;
    }

    // ---- helpers ----

    private static bool Matches(ISymbol symbol, string key)
    {
        var docId = symbol.GetDocumentationCommentId();
        if (!string.IsNullOrWhiteSpace(docId) && string.Equals(docId, key, StringComparison.Ordinal))
            return true;

        if (string.Equals(symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), key, StringComparison.Ordinal))
            return true;
        if (string.Equals(symbol.ToDisplayString(), key, StringComparison.Ordinal))
            return true;
        if (string.Equals(symbol.Name, key, StringComparison.Ordinal))
            return true;

        var containing = symbol.ContainingType?.ToDisplayString();
        return containing is not null && string.Equals($"{containing}.{symbol.Name}", key, StringComparison.Ordinal);
    }

    private static SymbolResolutionDto Resolved(ISymbol symbol, string matchedBy, Project? project) =>
        new(AnalysisStatuses.Ok, matchedBy, ToInfo(symbol, project), [], null, null);

    private static SymbolResolutionDto NotFound(string key, string code, string message) =>
        new(AnalysisStatuses.NotFound, "none", null, [], code, message);

    private static Project? FindProject(Solution solution, ISymbol symbol)
    {
        var tree = symbol.Locations.FirstOrDefault(l => l.IsInSource)?.SourceTree;
        if (tree is null)
            return null;
        return solution.Projects.FirstOrDefault(p =>
            p.Documents.Any(d => string.Equals(d.FilePath, tree.FilePath, StringComparison.OrdinalIgnoreCase)));
    }

    private static string? NormalizeKind(string? kind) =>
        string.IsNullOrWhiteSpace(kind) || kind.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : kind.ToLowerInvariant();

    private static string GetKind(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol nt => nt.TypeKind switch
        {
            TypeKind.Class => "class",
            TypeKind.Interface => "interface",
            TypeKind.Struct => "struct",
            TypeKind.Enum => "enum",
            TypeKind.Delegate => "delegate",
            _ => "type"
        },
        IMethodSymbol m => m.MethodKind == MethodKind.Constructor ? "constructor" : "method",
        IPropertySymbol => "property",
        IFieldSymbol => "field",
        IEventSymbol => "event",
        INamespaceSymbol => "namespace",
        _ => symbol.Kind.ToString().ToLowerInvariant()
    };

    private static CodeSymbolInfoDto ToInfo(ISymbol symbol, Project? project)
    {
        var loc = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        var span = loc?.GetMappedLineSpan();
        var modifiers = string.Join(' ', new[]
        {
            symbol.IsStatic ? "static" : null,
            symbol.IsAbstract ? "abstract" : null,
            symbol.IsVirtual ? "virtual" : null,
            symbol.IsOverride ? "override" : null,
            symbol.IsSealed ? "sealed" : null,
            symbol is IMethodSymbol { IsAsync: true } ? "async" : null,
        }.Where(m => m is not null));

        var id = symbol.GetDocumentationCommentId() ?? symbol.Name;
        return new CodeSymbolInfoDto(
            symbol.Name, GetKind(symbol),
            symbol.ContainingNamespace?.ToDisplayString() ?? string.Empty,
            symbol.ContainingType?.ToDisplayString() ?? string.Empty,
            symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
            symbol.DeclaredAccessibility.ToString(),
            modifiers,
            span?.Path ?? string.Empty,
            (span?.StartLinePosition.Line ?? -1) + 1,
            (span?.StartLinePosition.Character ?? -1) + 1,
            id)
        {
            Project = project?.Name,
            Assembly = project?.AssemblyName,
            MatchKind = "symbol",
            DocumentationId = id
        };
    }

    private static CodeLocationDto? ToSymbolLocation(ISymbol symbol)
    {
        var loc = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        return loc is null ? null : ToLocation(loc);
    }

    private static CodeLocationDto? ToLocation(Location location)
    {
        if (!location.IsInSource)
            return null;

        var span = location.GetMappedLineSpan();
        var line = span.StartLinePosition.Line + 1;
        var column = span.StartLinePosition.Character + 1;
        string? lineText = null;

        if (location.SourceTree is { } tree)
        {
            var text = tree.GetText();
            var lineIndex = tree.GetLineSpan(location.SourceSpan).StartLinePosition.Line;
            lineText = text.Lines[lineIndex].ToString().Trim();
        }

        return new CodeLocationDto(span.Path ?? string.Empty, line, column, lineText);
    }

    private static CodeCallerDto? ToCaller(SymbolCallerInfo caller)
    {
        var loc = caller.Locations.FirstOrDefault(l => l.IsInSource);
        if (loc is null)
            return null;

        var span = loc.GetMappedLineSpan();
        return new CodeCallerDto(
            caller.CallingSymbol.ToDisplayString(),
            span.Path ?? string.Empty,
            span.StartLinePosition.Line + 1,
            span.StartLinePosition.Character + 1,
            null);
    }

    private static CodeSymbolTreeDto Empty(string symbolKey, string reason) =>
        new(CreateStub(symbolKey), null, [], [], [], [], [], [], [], [], [], [reason]);

    private static CodeSymbolInfoDto CreateStub(string symbolKey) =>
        new(symbolKey, "unknown", string.Empty, string.Empty, string.Empty, "NotApplicable", string.Empty, string.Empty, 0, 0, symbolKey);

    private sealed record ResolvedSymbol(
        ISymbol? Symbol,
        Project? Project,
        IReadOnlyList<(ISymbol Symbol, Project Project)> Candidates,
        string? ErrorCode,
        string? ErrorMessage);
}
