using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;


namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Builds a bounded method call graph (incoming + outgoing edges) using Roslyn semantic
/// operations. Interface/virtual calls are represented as possible targets (inferred);
/// unresolved dynamic/reflection calls are flagged.
/// </summary>
public sealed class CallGraphService(SolutionWorkspace workspace, DataFlowService? dataFlow = null)
{
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly DataFlowService? _dataFlow = dataFlow;

    public Task<MethodCallGraphDto> GetCallGraphAsync(
        string symbolKey, int maxDepth, int limit, CancellationToken ct) =>
        GetCallGraphAsync(symbolKey, maxDepth, limit, "outgoing", false, true, ct);

    public async Task<MethodCallGraphDto> GetCallGraphAsync(
        string symbolKey, int maxDepth, int limit, string direction, bool includeDataFlow,
        bool includeInterfaceImplementations, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var root = await ResolveSymbolAsync(solution, symbolKey, ct);
        if (root is null)
            return new MethodCallGraphDto(symbolKey, symbolKey, [], [], 0, false, ["symbol key not resolvable"]);

        var maxDepthClamped = Math.Clamp(maxDepth <= 0 ? 3 : maxDepth, 1, 10);
        var limitClamped = Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000);

        var nodes = new Dictionary<string, CallGraphNodeDto>(StringComparer.Ordinal);
        var edges = new List<CallEdgeDto>();
        var warnings = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var edgeSeen = new HashSet<string>(StringComparer.Ordinal);

        AddNode(nodes, root);

        // BFS over outgoing calls up to maxDepth.
        var queue = new Queue<(ISymbol Symbol, int Depth)>();
        queue.Enqueue((root, 0));
        visited.Add(root.GetDocumentationCommentId() ?? root.Name);

        while (queue.Count > 0 && edges.Count < limitClamped)
        {
            ct.ThrowIfCancellationRequested();
            var (current, depth) = queue.Dequeue();

            if (depth >= maxDepthClamped)
                continue;

            foreach (var callee in await GetCalleesAsync(current, solution, ct))
            {
                if (edges.Count >= limitClamped)
                    break;

                var edgeKey = $"{current.GetDocumentationCommentId()}->{callee.SymbolKey}";
                if (!edgeSeen.Add(edgeKey))
                    continue;

                if (callee.Symbol is not null)
                    AddNode(nodes, callee.Symbol);

                edges.Add(new CallEdgeDto(
                    current.GetDocumentationCommentId() ?? current.Name,
                    current.ToDisplayString(),
                    callee.SymbolKey,
                    callee.DisplayName,
                    callee.Kind,
                    callee.Note));

                if (callee.Symbol is not null && visited.Add(callee.SymbolKey))
                    queue.Enqueue((callee.Symbol, depth + 1));
            }
        }

        if (edges.Count >= limitClamped)
            warnings.Add("call graph truncated at limit");

        if (direction.Contains("incoming", StringComparison.OrdinalIgnoreCase)
            || direction.Contains("both", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var caller in await SymbolFinder.FindCallersAsync(root, solution, ct))
            {
                if (edges.Count >= limitClamped)
                    break;
                var callerSymbol = caller.CallingSymbol;
                AddNode(nodes, callerSymbol);
                var fromKey = callerSymbol.GetDocumentationCommentId() ?? callerSymbol.Name;
                var toKey = root.GetDocumentationCommentId() ?? root.Name;
                var edgeKey = $"{fromKey}->{toKey}:incoming";
                if (!edgeSeen.Add(edgeKey))
                    continue;
                edges.Add(new CallEdgeDto(
                    fromKey,
                    callerSymbol.ToDisplayString(),
                    toKey,
                    root.ToDisplayString(),
                    EvidenceKind.ConfirmedStatic,
                    "incoming caller"));
            }
        }

        IReadOnlyList<DataFlowDto> dataFlows = [];
        if (includeDataFlow && _dataFlow is not null)
        {
            var flow = await _dataFlow.TraceAsync(symbolKey, ct);
            dataFlows = flow.Flows;
            warnings.AddRange(flow.Warnings);
        }

        return new MethodCallGraphDto(
            root.GetDocumentationCommentId() ?? root.Name,
            root.ToDisplayString(),
            nodes.Values.ToList(),
            edges,
            maxDepthClamped,
            edges.Count >= limitClamped,
            warnings)
        {
            DataFlow = dataFlows
        };
    }

    private static void AddNode(Dictionary<string, CallGraphNodeDto> nodes, ISymbol symbol)
    {
        var key = symbol.GetDocumentationCommentId() ?? symbol.Name;
        if (nodes.ContainsKey(key))
            return;

        var loc = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        var span = loc?.GetMappedLineSpan();
        nodes[key] = new CallGraphNodeDto(
            key,
            symbol.ToDisplayString(),
            span?.Path ?? string.Empty,
            (span?.StartLinePosition.Line ?? -1) + 1,
            (span?.StartLinePosition.Character ?? -1) + 1);
    }

    private static async Task<IReadOnlyList<CalleeInfo>> GetCalleesAsync(
        ISymbol symbol, Solution solution, CancellationToken ct)
    {
        var result = new List<CalleeInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var syntaxRef in symbol.DeclaringSyntaxReferences)
        {
            ct.ThrowIfCancellationRequested();
            var node = syntaxRef.GetSyntax();
            Compilation? compilation = null;
            foreach (var candidateProject in solution.Projects)
            {
                var candidateCompilation = await candidateProject.GetCompilationAsync(ct);
                if (candidateCompilation is not null && candidateCompilation.SyntaxTrees.Contains(syntaxRef.SyntaxTree))
                {
                    compilation = candidateCompilation;
                    break;
                }
            }
            if (compilation is null)
                continue;
            var model = compilation.GetSemanticModel(syntaxRef.SyntaxTree);

            foreach (var invocation in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var info = model.GetSymbolInfo(invocation);
                var target = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();

                if (target is null)
                {
                    // Dynamic/reflection invocation.
                    var text = invocation.ToString().Trim();
                    var key = "unresolved:" + text;
                    if (seen.Add(key))
                        result.Add(new CalleeInfo(null, key, text, EvidenceKind.Unresolved, "unresolved invocation"));
                    continue;
                }

                if (!target.Locations.Any(l => l.IsInSource))
                    continue;

                var targetKey = target.GetDocumentationCommentId() ?? target.Name;
                if (!seen.Add(targetKey))
                    continue;

                var kind = target is IMethodSymbol { IsVirtual: true } or IMethodSymbol { IsAbstract: true }
                    ? EvidenceKind.Inferred
                    : EvidenceKind.ConfirmedStatic;

                result.Add(new CalleeInfo(target, targetKey, target.ToDisplayString(), kind,
                    kind == EvidenceKind.Inferred ? "virtual/interface dispatch" : null));
            }
        }

        return result;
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

    private sealed record CalleeInfo(ISymbol? Symbol, string SymbolKey, string DisplayName, EvidenceKind Kind, string? Note);
}