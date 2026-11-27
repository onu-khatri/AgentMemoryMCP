using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Finds explicit throw/catch sites and ASP.NET Core exception middleware/handler mappings.
/// </summary>
public sealed class ExceptionFlowService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    public Task<ExceptionFlowTraceDto> TraceAsync(string? exceptionType, CancellationToken ct) =>
        TraceAsync(exceptionType, projectFilter: null, fileFilter: null, limit: int.MaxValue, offset: 0, ct);

    public async Task<ExceptionFlowTraceDto> TraceAsync(
        string? exceptionType, string? projectFilter, string? fileFilter, int limit, int offset,
        CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var throwSites = new List<ExceptionFlowDto>();
        var catchSites = new List<ExceptionFlowDto>();
        var handlers = new List<ExceptionFlowDto>();
        var warnings = new List<string>();

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            if (!Matches(document.Project.Name, document.FilePath, projectFilter, fileFilter))
                continue;
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;

            // Throw sites.
            foreach (var throwStmt in root.DescendantNodes().OfType<ThrowStatementSyntax>())
            {
                var type = InferExceptionType(throwStmt);
                if (!string.IsNullOrWhiteSpace(exceptionType)
                    && (type is null || !type.Contains(exceptionType, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var span = throwStmt.GetLocation().GetMappedLineSpan();
                throwSites.Add(new ExceptionFlowDto(
                    "throw", type ?? "unknown",
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    throwStmt.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text,
                    EvidenceKind.ConfirmedStatic));
            }

            // Catch sites.
            foreach (var catchClause in root.DescendantNodes().OfType<CatchClauseSyntax>())
            {
                var type = catchClause.Declaration?.Type.ToString() ?? "catch-all";
                if (!string.IsNullOrWhiteSpace(exceptionType)
                    && !type.Contains(exceptionType, StringComparison.OrdinalIgnoreCase))
                    continue;

                var span = catchClause.GetLocation().GetMappedLineSpan();
                catchSites.Add(new ExceptionFlowDto(
                    "catch", type,
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    catchClause.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text,
                    EvidenceKind.ConfirmedStatic));
            }

            // Exception middleware/handler mappings (UseExceptionHandler / AddExceptionHandler).
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = GetMethodName(invocation);
                if (methodName is not ("UseExceptionHandler" or "AddExceptionHandler"))
                    continue;
                if (!string.IsNullOrWhiteSpace(exceptionType))
                    continue;

                var span = invocation.GetLocation().GetMappedLineSpan();
                handlers.Add(new ExceptionFlowDto(
                    "handler", methodName,
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    null,
                    EvidenceKind.ConfirmedStatic,
                    "ASP.NET Core exception middleware/handler"));
            }
        }

        if (throwSites.Count == 0 && catchSites.Count == 0 && handlers.Count == 0)
            warnings.Add("no throw/catch sites or exception handlers found");

        var pageSize = Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000);
        var skip = Math.Max(0, offset);
        return new ExceptionFlowTraceDto(
            throwSites.Skip(skip).Take(pageSize).ToList(),
            catchSites.Skip(skip).Take(pageSize).ToList(),
            handlers.Skip(skip).Take(pageSize).ToList(),
            warnings);
    }

    private static bool Matches(string? project, string? file, string? projectFilter, string? fileFilter)
    {
        if (!string.IsNullOrWhiteSpace(projectFilter)
            && (project is null || !project.Contains(projectFilter, StringComparison.OrdinalIgnoreCase)))
            return false;
        if (!string.IsNullOrWhiteSpace(fileFilter)
            && (file is null || !file.Replace('\\', '/').Contains(fileFilter.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)))
            return false;
        return true;
    }

    private static string? InferExceptionType(ThrowStatementSyntax throwStmt)
    {
        if (throwStmt.Expression is ObjectCreationExpressionSyntax creation)
            return creation.Type.ToString();
        if (throwStmt.Expression is IdentifierNameSyntax identifier)
            return identifier.Identifier.Text;
        return throwStmt.Expression?.ToString();
    }

    private static string? GetMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };
}