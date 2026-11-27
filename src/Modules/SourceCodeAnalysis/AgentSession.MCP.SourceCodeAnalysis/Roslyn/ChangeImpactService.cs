using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Maps changed line ranges to Roslyn symbols and traverses change impact (references,
/// implementations, overrides, callers, endpoints, entity usage, tests).
/// </summary>
public sealed class ChangeImpactService(
    SolutionWorkspace workspace,
    GitDiffService gitDiff,
    ServiceRegistrationService? serviceRegistration = null)
{
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly GitDiffService _gitDiff = gitDiff;
    private readonly ServiceRegistrationService? _serviceRegistration = serviceRegistration;

    public async Task<ChangedSymbolsDto> GetChangedSymbolsAsync(string? baseRevision, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var changedFiles = await _gitDiff.GetChangedFilesAsync(baseRevision, ct);
        var symbols = new List<ChangedSymbolDto>();
        var unmapped = new List<string>();
        var warnings = new List<string>();

        if (changedFiles.Count == 0)
        {
            if (_gitDiff.LastError is not null)
                warnings.Add($"{_gitDiff.LastError}: no changed files could be read");
            else
                warnings.Add("no changes detected; the working tree matches the base revision");
        }

        foreach (var file in changedFiles)
        {
            ct.ThrowIfCancellationRequested();
            var document = FindDocument(solution, file.Path);
            if (document is null)
            {
                unmapped.Add(file.Path);
                continue;
            }

            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
            {
                unmapped.Add(file.Path);
                continue;
            }

            var text = await document.GetTextAsync(ct);
            var mapped = false;
            foreach (var line in file.ChangedLines)
            {
                var position = text.Lines.GetPosition(new LinePosition(Math.Max(0, line - 1), 0));
                var node = root.FindNode(new TextSpan(position, 0));
                var symbol = await FindEnclosingSymbolAsync(document, node, ct);
                if (symbol is null)
                    continue;

                var span = symbol.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan();
                symbols.Add(new ChangedSymbolDto(
                    symbol.GetDocumentationCommentId() ?? symbol.Name,
                    symbol.ToDisplayString(),
                    GetKind(symbol),
                    document.Project.Name,
                    document.FilePath ?? string.Empty,
                    (span?.StartLinePosition.Line ?? -1) + 1,
                    (span?.StartLinePosition.Character ?? -1) + 1,
                    EvidenceKind.ConfirmedStatic));
                mapped = true;
            }

            if (!mapped)
                unmapped.Add(file.Path);
        }

        return new ChangedSymbolsDto(
            baseRevision ?? "HEAD",
            symbols.DistinctBy(s => s.SymbolKey).OrderBy(s => s.DisplayName, StringComparer.Ordinal).ToList(),
            unmapped,
            warnings);
    }

    public async Task<ChangeImpactDto> AnalyzeChangeImpactAsync(string symbolKey, int maxDepth, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var symbol = await ResolveSymbolAsync(solution, symbolKey, ct);
        if (symbol is null)
            return new ChangeImpactDto(symbolKey, symbolKey, [], [], [$"symbol '{symbolKey}' not resolvable"]);

        var maxDepthClamped = Math.Clamp(maxDepth <= 0 ? 2 : maxDepth, 1, 10);
        var direct = new List<ImpactDto>();
        var transitive = new List<ImpactDto>();
        var warnings = new List<string>();

        // Direct impacts: references, implementations, overrides, callers.
        var references = new List<ImpactDto>();
        foreach (var reference in await SymbolFinder.FindReferencesAsync(symbol, solution, ct))
        {
            foreach (var location in reference.Locations.Where(l => l.Location.IsInSource))
            {
                var impact = await ToImpactAsync(location.Location, solution, "reference", EvidenceKind.ConfirmedStatic, 1, ct);
                if (impact is not null)
                    references.Add(impact);
            }
        }

        var implementations = (await SymbolFinder.FindImplementationsAsync(symbol, solution, null, ct))
            .Select(s => ToImpact(s, "implementation", EvidenceKind.ConfirmedStatic, 1))
            .Where(i => i is not null).Cast<ImpactDto>().ToList();

        if (symbol is INamedTypeSymbol interfaceSymbol)
        {
            foreach (var project in solution.Projects)
            {
                var compilation = await _workspace.GetCompilationAsync(project, ct);
                if (compilation is null)
                    continue;
                foreach (var named in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
                {
                    if (named.TypeKind != TypeKind.Class || named.IsAbstract)
                        continue;
                    if (!named.AllInterfaces.Any(i => i.Name == interfaceSymbol.Name))
                        continue;
                    var impact = ToImpact(named, "implementation", EvidenceKind.ConfirmedStatic, 1);
                    if (impact is not null)
                        implementations.Add(impact);
                }
            }
        }

        if (implementations.Count == 0 && _serviceRegistration is not null && symbol is INamedTypeSymbol namedInterface)
        {
            var resolved = await _serviceRegistration.ResolveAsync(namedInterface.Name, ct);
            foreach (var implementation in resolved.Implementations)
            {
                var impact = new ImpactDto(
                    implementation.ImplementationType,
                    implementation.ImplementationType,
                    "implementation",
                    implementation.File,
                    implementation.Line,
                    implementation.Column,
                    implementation.Kind,
                    1,
                    implementation.Note);
                implementations.Add(impact);
            }
        }

        var overrides = (await SymbolFinder.FindOverridesAsync(symbol, solution, null, ct))
            .Select(s => ToImpact(s, "override", EvidenceKind.ConfirmedStatic, 1))
            .Where(i => i is not null).Cast<ImpactDto>();

        var callers = (await SymbolFinder.FindCallersAsync(symbol, solution, ct))
            .Select(c => ToImpact(c.CallingSymbol, "caller", EvidenceKind.ConfirmedStatic, 1))
            .Where(i => i is not null).Cast<ImpactDto>();

        direct.AddRange(references);
        direct.AddRange(implementations);
        direct.AddRange(overrides);
        direct.AddRange(callers);

        // Transitive impacts: one more hop from direct references (bounded).
        if (maxDepthClamped > 1)
        {
            foreach (var directRef in direct.Take(50))
            {
                ct.ThrowIfCancellationRequested();
                var target = await ResolveSymbolAsync(solution, directRef.SymbolKey, ct);
                if (target is null)
                    continue;
                foreach (var reference in await SymbolFinder.FindReferencesAsync(target, solution, ct))
                {
                    foreach (var location in reference.Locations.Where(l => l.Location.IsInSource))
                    {
                        var impact = await ToImpactAsync(location.Location, solution, "transitive-reference", EvidenceKind.Inferred, 2, ct);
                        if (impact is not null)
                            transitive.Add(impact);
                    }
                }
            }
        }

        if (direct.Count == 0)
            warnings.Add("no direct impacts found");

        return new ChangeImpactDto(
            symbol.GetDocumentationCommentId() ?? symbol.Name,
            symbol.ToDisplayString(),
            direct.DistinctBy(i => (i.SymbolKey, i.Relationship)).ToList(),
            transitive.DistinctBy(i => (i.SymbolKey, i.Relationship)).ToList(),
            warnings);
    }

    public async Task<ChangeImpactDto> AnalyzeDiffImpactAsync(string? baseRevision, int maxDepth, CancellationToken ct)
    {
        var changed = await GetChangedSymbolsAsync(baseRevision, ct);
        var allDirect = new List<ImpactDto>();
        var allTransitive = new List<ImpactDto>();
        var warnings = new List<string>(changed.Warnings);

        foreach (var symbol in changed.Symbols.Take(20))
        {
            ct.ThrowIfCancellationRequested();
            var impact = await AnalyzeChangeImpactAsync(symbol.SymbolKey, maxDepth, ct);
            allDirect.AddRange(impact.DirectImpacts);
            allTransitive.AddRange(impact.TransitiveImpacts);
        }

        return new ChangeImpactDto(
            $"diff:{baseRevision ?? "HEAD"}",
            $"{changed.Symbols.Count} changed symbol(s)",
            allDirect.DistinctBy(i => (i.SymbolKey, i.Relationship)).ToList(),
            allTransitive.DistinctBy(i => (i.SymbolKey, i.Relationship)).ToList(),
            warnings);
    }

    public async Task<ChangeImpactReportDto> AnalyzeReportAsync(
        string? symbolKey, string? baseRevision, int maxDepth, bool includeTests, bool includeEndpoints,
        bool includeEntities, int limit, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(symbolKey) && !string.IsNullOrWhiteSpace(baseRevision))
            return new ChangeImpactReportDto(
                symbolKey, symbolKey, [], [], [], [],
                ["provide either symbolKey or baseRevision, not both"])
            { Summary = "invalid input" };

        if (!string.IsNullOrWhiteSpace(symbolKey))
        {
            var impact = await AnalyzeChangeImpactAsync(symbolKey, maxDepth, ct);
            var warnings = new List<string>(impact.Warnings);
            if (includeTests || includeEndpoints || includeEntities)
                warnings.Add("test/endpoint/entity enrichment is reported by the dedicated tools in this build");
            return new ChangeImpactReportDto(
                impact.RootSymbolKey,
                impact.RootDisplayName,
                [],
                impact.DirectImpacts,
                impact.TransitiveImpacts,
                [],
                warnings)
            {
                Summary = $"{impact.DirectImpacts.Count} direct, {impact.TransitiveImpacts.Count} transitive impact(s)"
            };
        }

        var changed = await GetChangedSymbolsAsync(baseRevision, ct);
        var diffImpact = await AnalyzeDiffImpactAsync(baseRevision, maxDepth, ct);
        var allWarnings = new List<string>(changed.Warnings);
        allWarnings.AddRange(diffImpact.Warnings);
        if (includeTests || includeEndpoints || includeEntities)
            allWarnings.Add("test/endpoint/entity enrichment is reported by the dedicated tools in this build");

        return new ChangeImpactReportDto(
            diffImpact.RootSymbolKey,
            diffImpact.RootDisplayName,
            changed.Symbols,
            diffImpact.DirectImpacts,
            diffImpact.TransitiveImpacts,
            changed.UnmappedFiles,
            allWarnings.Distinct(StringComparer.Ordinal).ToList())
        {
            Summary = $"{changed.Symbols.Count} changed symbol(s), {diffImpact.DirectImpacts.Count} direct, {diffImpact.TransitiveImpacts.Count} transitive impact(s)"
        };
    }

    private static async Task<ImpactDto?> ToImpactAsync(Location location, Solution solution, string relationship, EvidenceKind kind, int depth, CancellationToken ct)
    {
        if (!location.IsInSource)
            return null;
        var span = location.GetMappedLineSpan();
        var file = span.Path ?? string.Empty;

        var document = solution.Projects.SelectMany(p => p.Documents)
            .FirstOrDefault(d => string.Equals(d.FilePath, file, StringComparison.OrdinalIgnoreCase));
        if (document is not null && location.SourceTree is not null)
        {
            var root = location.SourceTree.GetRoot();
            var node = root.FindNode(location.SourceSpan);
            var enclosing = await FindEnclosingSymbolAsync(document, node, ct);
            if (enclosing is not null)
                return ToImpact(enclosing, relationship, kind, depth);
        }

        return new ImpactDto(
            $"{file}:{span.StartLinePosition.Line + 1}:{span.StartLinePosition.Character + 1}",
            file,
            relationship,
            file,
            span.StartLinePosition.Line + 1,
            span.StartLinePosition.Character + 1,
            kind,
            depth,
            "enclosing symbol could not be resolved");
    }

    private static ImpactDto? ToImpact(ISymbol symbol, string relationship, EvidenceKind kind, int depth)
    {
        var loc = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        if (loc is null)
            return null;
        var span = loc.GetMappedLineSpan();
        return new ImpactDto(
            symbol.GetDocumentationCommentId() ?? symbol.Name,
            symbol.ToDisplayString(),
            relationship,
            span.Path ?? string.Empty,
            span.StartLinePosition.Line + 1,
            span.StartLinePosition.Character + 1,
            kind,
            depth);
    }

    private static Document? FindDocument(Solution solution, string path)
    {
        var normalized = path.Replace('\\', '/');
        return solution.Projects.SelectMany(p => p.Documents)
            .FirstOrDefault(d => d.FilePath is not null && d.FilePath.Replace('\\', '/').EndsWith(normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<ISymbol?> FindEnclosingSymbolAsync(Document document, SyntaxNode node, CancellationToken ct)
    {
        var model = await document.GetSemanticModelAsync(ct);
        if (model is null)
            return null;

        for (var current = node; current is not null; current = current.Parent!)
        {
            var symbol = model.GetDeclaredSymbol(current) ?? model.GetSymbolInfo(current).Symbol;
            if (symbol is IMethodSymbol or INamedTypeSymbol or IPropertySymbol or IFieldSymbol)
                return symbol;
        }
        return null;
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

    private static string GetKind(ISymbol symbol) => symbol switch
    {
        IMethodSymbol => "method",
        INamedTypeSymbol => "type",
        IPropertySymbol => "property",
        IFieldSymbol => "field",
        _ => symbol.Kind.ToString().ToLowerInvariant()
    };
}