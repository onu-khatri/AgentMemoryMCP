using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Discovers EF Core DbContext classes, DbSet&lt;T&gt; entities, and read/insert/update/delete
/// database operations. Reports unknown mappings instead of guessing table names.
/// </summary>
public sealed class DbContextModelService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    public Task<DbContextModelDto> GetModelAsync(string? contextFilter, CancellationToken ct) =>
        GetModelAsync(contextFilter, includeMappings: true, ct);

    public async Task<DbContextModelDto> GetModelAsync(string? contextFilter, bool includeMappings, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var contexts = new List<DbContextDto>();
        var warnings = new List<string>();

        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation is null)
                continue;

            foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type))
            {
                if (type is not INamedTypeSymbol named || named.TypeKind != TypeKind.Class)
                    continue;
                if (!IsDbContext(named))
                    continue;

                if (!string.IsNullOrWhiteSpace(contextFilter)
                    && !named.Name.Contains(contextFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var entities = new List<DbSetEntityDto>();
                foreach (var member in named.GetMembers())
                {
                    if (member is not IPropertySymbol prop)
                        continue;
                    if (prop.Type is not INamedTypeSymbol propType || propType.Name != "DbSet")
                        continue;
                    var entityType = propType.TypeArguments.FirstOrDefault();
                    if (entityType is null)
                        continue;

                    entities.Add(new DbSetEntityDto(
                        entityType.ToDisplayString(),
                        prop.Name,
                        null, // table name requires explicit ToTable mapping (not statically resolved here)
                        null,
                        EvidenceKind.ConfirmedStatic));
                }

                var loc = named.Locations.FirstOrDefault(l => l.IsInSource);
                var span = loc?.GetMappedLineSpan();
                contexts.Add(new DbContextDto(
                    named.Name,
                    span?.Path ?? string.Empty,
                    (span?.StartLinePosition.Line ?? -1) + 1,
                    (span?.StartLinePosition.Character ?? -1) + 1,
                    entities,
                    entities.Count == 0
                        ? ["no DbSet/IDbSet/Set<T> entity was statically resolved; inherited or package-only context may need source exposure"]
                        : []));
            }
        }

        if (contexts.Count == 0)
            warnings.Add("no DbContext classes found");

        return new DbContextModelDto(
            contexts.OrderBy(c => c.Name, StringComparer.Ordinal).ToList(),
            warnings);
    }

    public Task<DatabaseOperationsDto> FindOperationsAsync(string? entityFilter, CancellationToken ct) =>
        FindOperationsAsync(entityFilter, operationFilter: null, includeTests: true, limit: int.MaxValue, offset: 0, ct);

    public async Task<DatabaseOperationsDto> FindOperationsAsync(
        string? entityFilter, string? operationFilter, bool includeTests, int limit, int offset,
        CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var operations = new List<DatabaseOperationDto>();
        var warnings = new List<string>();

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            if (!includeTests && IsTestProject(document.Project.Name, document.FilePath))
                continue;
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;
            var model = await document.GetSemanticModelAsync(ct);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = GetMethodName(invocation);
                var (operation, commitsWrite) = methodName switch
                {
                    "Add" or "AddRange" => ("insert", false),
                    "Update" or "UpdateRange" => ("update", false),
                    "Remove" or "RemoveRange" => ("delete", false),
                    "ExecuteUpdate" or "ExecuteUpdateAsync" => ("update", true),
                    "ExecuteDelete" or "ExecuteDeleteAsync" => ("delete", true),
                    "SaveChanges" or "SaveChangesAsync" => ("commit", true),
                    _ => (null, false)
                };

                if (operation is null || !IsEfOperation(invocation, methodName, model))
                    continue;

                var entityType = InferEntityType(invocation, model);
                if (!string.IsNullOrWhiteSpace(entityFilter)
                    && (entityType is null || !entityType.Contains(entityFilter, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var containingMethod = invocation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                var span = invocation.GetLocation().GetMappedLineSpan();
                operations.Add(new DatabaseOperationDto(
                    operation,
                    entityType ?? "unknown",
                    containingMethod?.Identifier.Text ?? "<unknown>",
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    commitsWrite,
                    entityType is null ? EvidenceKind.Unresolved : EvidenceKind.ConfirmedStatic,
                    entityType is null ? "entity type could not be statically resolved" : null));
            }
        }

        var filtered = string.IsNullOrWhiteSpace(operationFilter)
            ? operations
            : operations.Where(o => o.Operation.Equals(operationFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        var ordered = filtered.OrderBy(o => o.MethodName, StringComparer.Ordinal).ThenBy(o => o.Line).ToList();
        var page = ordered.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000)).ToList();
        return new DatabaseOperationsDto(page, warnings);
    }

    private static bool IsTestProject(string? project, string? file) =>
        (project?.Contains("Test", StringComparison.OrdinalIgnoreCase) ?? false)
        || (file?.Replace('\\', '/').Contains("/Tests/", StringComparison.OrdinalIgnoreCase) ?? false);

    private static bool IsEfOperation(InvocationExpressionSyntax invocation, string? methodName, SemanticModel? model)
    {
        if (methodName is "ExecuteUpdate" or "ExecuteUpdateAsync" or "ExecuteDelete" or "ExecuteDeleteAsync"
            or "SaveChanges" or "SaveChangesAsync")
            return true;

        if (model is null || invocation.Expression is not MemberAccessExpressionSyntax member)
            return false;

        var receiverType = model.GetTypeInfo(member.Expression).Type as INamedTypeSymbol;
        if (receiverType is null || receiverType.TypeKind == TypeKind.Error)
            return methodName is "Add" or "AddRange" or "Update" or "UpdateRange" or "Remove" or "RemoveRange";

        if (receiverType.Name == "DbSet")
            return true;
        if (IsDbContext(receiverType))
            return true;
        if (receiverType.AllInterfaces.Any(i => i.Name == "IQueryable"))
            return true;
        return receiverType.Name.Contains("Repository", StringComparison.OrdinalIgnoreCase)
               || receiverType.AllInterfaces.Any(i => i.Name.Contains("Repository", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDbContext(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name == "DbContext")
                return true;
        }
        return false;
    }

    private static string? InferEntityType(InvocationExpressionSyntax invocation, SemanticModel? model)
    {
        // DbSet<T>.Add(entity) / context.Add<T>(entity): explicit generic type argument.
        if (invocation.Expression is MemberAccessExpressionSyntax member
            && member.Name is GenericNameSyntax generic)
            return generic.TypeArgumentList.Arguments.FirstOrDefault()?.ToString();

        // context.Add(entity): infer from the receiver's DbSet<T> type argument (semantic).
        if (model is not null && invocation.Expression is MemberAccessExpressionSyntax { Expression: { } receiver })
        {
            var receiverType = model.GetTypeInfo(receiver).Type;
            if (receiverType is INamedTypeSymbol { Name: "DbSet", TypeArguments.Length: > 0 } dbSet)
                return dbSet.TypeArguments[0].Name;
        }

        // Fallback: infer from the argument's declared type (semantic), else its identifier text.
        var arg = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        if (model is not null && arg is not null)
        {
            var argType = model.GetTypeInfo(arg).Type;
            if (argType is not null && argType.Name != "Object")
                return argType.Name;
        }
        if (arg is IdentifierNameSyntax identifier)
            return identifier.Identifier.Text;

        return null;
    }

    private static string? GetMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };
}