using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Bounded intraprocedural data-flow analysis: traces parameter/variable → assignment →
/// return relationships within a single method. Does not promise cross-method taint analysis.
/// </summary>
public sealed class DataFlowService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    public async Task<MethodDataFlowDto> TraceAsync(string symbolKey, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var symbol = await ResolveSymbolAsync(solution, symbolKey, ct);
        if (symbol is null)
            return new MethodDataFlowDto(symbolKey, symbolKey, [], [$"symbol '{symbolKey}' not resolvable"]);

        var flows = new List<DataFlowDto>();
        var warnings = new List<string>();

        foreach (var syntaxRef in symbol.DeclaringSyntaxReferences)
        {
            ct.ThrowIfCancellationRequested();
            var node = syntaxRef.GetSyntax();

            // Handle both methods and constructors (both have a parameter list + body).
            var parameterList = node switch
            {
                MethodDeclarationSyntax m => m.ParameterList,
                ConstructorDeclarationSyntax c => c.ParameterList,
                _ => null
            };
            if (parameterList is null)
                continue;

            // Parameters are sources.
            var parameters = parameterList.Parameters
                .Select(p => p.Identifier.Text)
                .ToHashSet(StringComparer.Ordinal);

            // Trace assignments: variable = expression (source → sink).
            foreach (var assignment in node.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                var left = assignment.Left.ToString();
                var right = assignment.Right.ToString();
                var span = assignment.GetLocation().GetMappedLineSpan();

                // Parameter → field/property assignment (e.g., this.X = param).
                if (assignment.Left is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } memberAccess)
                {
                    var source = FindSource(right, parameters);
                    flows.Add(new DataFlowDto(
                        source ?? right,
                        memberAccess.Name.Identifier.Text,
                        "assign",
                        syntaxRef.SyntaxTree.FilePath,
                        span.StartLinePosition.Line + 1,
                        span.StartLinePosition.Character + 1,
                        source is not null ? EvidenceKind.ConfirmedStatic : EvidenceKind.Inferred,
                        source is null ? "source not a direct parameter" : null));
                }
                // Local variable assignment.
                else if (assignment.Left is IdentifierNameSyntax leftId)
                {
                    var source = FindSource(right, parameters);
                    flows.Add(new DataFlowDto(
                        source ?? right,
                        leftId.Identifier.Text,
                        "assign",
                        syntaxRef.SyntaxTree.FilePath,
                        span.StartLinePosition.Line + 1,
                        span.StartLinePosition.Character + 1,
                        source is not null ? EvidenceKind.ConfirmedStatic : EvidenceKind.Inferred,
                        source is null ? "source not a direct parameter" : null));
                }
            }

            // Return statements: return expression (source → return sink).
            foreach (var returnStmt in node.DescendantNodes().OfType<ReturnStatementSyntax>())
            {
                if (returnStmt.Expression is null)
                    continue;
                var source = FindSource(returnStmt.Expression.ToString(), parameters);
                var span = returnStmt.GetLocation().GetMappedLineSpan();
                flows.Add(new DataFlowDto(
                    source ?? returnStmt.Expression.ToString(),
                    "return",
                    "return",
                    syntaxRef.SyntaxTree.FilePath,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    source is not null ? EvidenceKind.ConfirmedStatic : EvidenceKind.Inferred,
                    source is null ? "return value not a direct parameter" : null));
            }
        }

        if (flows.Count == 0)
            warnings.Add("no intraprocedural data flow found (method may be empty or have no assignments/returns)");

        return new MethodDataFlowDto(
            symbol.GetDocumentationCommentId() ?? symbol.Name,
            symbol.ToDisplayString(),
            flows,
            warnings);
    }

    private static string? FindSource(string expression, IReadOnlySet<string> parameters)
    {
        // If the expression directly references a parameter, that's the source.
        foreach (var param in parameters)
        {
            if (expression == param || expression.Contains($".{param}", StringComparison.Ordinal))
                return param;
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

            // Constructors are not enumerated by GetSymbolsWithName; resolve them explicitly.
            foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
            {
                foreach (var ctor in type.InstanceConstructors)
                {
                    if (ctor.GetDocumentationCommentId() == symbolKey)
                        return ctor;
                }
            }

            var byName = compilation.GetSymbolsWithName(n => n == symbolKey, SymbolFilter.TypeAndMember).FirstOrDefault();
            if (byName is not null)
                return byName;
        }
        return null;
    }
}