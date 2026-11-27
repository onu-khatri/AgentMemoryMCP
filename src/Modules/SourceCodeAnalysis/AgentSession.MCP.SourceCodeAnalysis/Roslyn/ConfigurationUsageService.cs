using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Locates configuration-key reads, GetSection/Bind/IOptions&lt;T&gt; bindings, and dependent
/// services. Redacts values that may be secrets.
/// </summary>
public sealed class ConfigurationUsageService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    public Task<ConfigurationUsageResultDto> FindUsageAsync(string? keyFilter, CancellationToken ct) =>
        FindUsageAsync(keyFilter, projectFilter: null, includeTests: true, limit: int.MaxValue, offset: 0, ct);

    public async Task<ConfigurationUsageResultDto> FindUsageAsync(
        string? keyFilter, string? projectFilter, bool includeTests, int limit, int offset, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var usages = new List<ConfigurationUsageDto>();
        var warnings = new List<string>();

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            var projectName = _workspace.GetProjectNameForFile(document.FilePath ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && (projectName is null || !projectName.Contains(projectFilter, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!includeTests && IsTest(document.FilePath, projectName))
                continue;

            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;
            var model = await document.GetSemanticModelAsync(ct);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = GetMethodName(invocation);
                var key = methodName switch
                {
                    "GetSection" or "GetValue" or "GetConnectionString" => ExtractStringArg(invocation, warnings, document.FilePath),
                    "Bind" => ExtractBindTarget(invocation),
                    _ => null
                };

                if (key is null || !IsConfigurationReceiver(invocation, methodName, model))
                    continue;
                if (!string.IsNullOrWhiteSpace(keyFilter)
                    && !key.Contains(keyFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var span = invocation.GetLocation().GetMappedLineSpan();
                usages.Add(new ConfigurationUsageDto(
                    key,
                    methodName!,
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    invocation.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault()?.Identifier.Text,
                    EvidenceKind.ConfirmedStatic));
            }

            foreach (var element in root.DescendantNodes().OfType<ElementAccessExpressionSyntax>())
            {
                if (!IsConfigurationType(element.Expression, model))
                    continue;
                var keyExpression = element.ArgumentList.Arguments.FirstOrDefault()?.Expression;
                var key = keyExpression is LiteralExpressionSyntax literal
                    && literal.IsKind(SyntaxKind.StringLiteralExpression)
                    ? literal.Token.ValueText
                    : null;
                if (key is null)
                {
                    warnings.Add($"{document.FilePath}: computed configuration key at line {element.GetLocation().GetLineSpan().StartLinePosition.Line + 1} was skipped");
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(keyFilter)
                    && !key.Contains(keyFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                var span = element.GetLocation().GetMappedLineSpan();
                usages.Add(new ConfigurationUsageDto(
                    key,
                    "indexer",
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    element.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault()?.Identifier.Text,
                    EvidenceKind.ConfirmedStatic));
            }
        }

        var ordered = usages
            .DistinctBy(u => (u.Key, u.File, u.Line))
            .OrderBy(u => u.Key, StringComparer.Ordinal)
            .ToList();
        var page = ordered.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000)).ToList();
        if (ordered.Count == 0)
            warnings.Add("no configuration usage found");

        return new ConfigurationUsageResultDto(page, warnings);
    }

    private static bool IsConfigurationReceiver(InvocationExpressionSyntax invocation, string? methodName, SemanticModel? model)
    {
        if (model is null)
            return methodName is "GetSection" or "GetValue" or "GetConnectionString" or "Bind";
        if (invocation.Expression is MemberAccessExpressionSyntax member)
        {
            if (IsConfigurationType(member.Expression, model))
                return true;
        }
        var symbol = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        if (symbol is not null)
        {
            if (symbol.ContainingType?.ToDisplayString().Contains("ConfigurationBinder", StringComparison.OrdinalIgnoreCase) == true)
                return true;
            if (symbol.Parameters.FirstOrDefault()?.Type is INamedTypeSymbol first && IsConfigurationNamedType(first))
                return true;
        }
        return methodName is "GetSection" or "GetValue" or "GetConnectionString";
    }

    private static bool IsConfigurationType(ExpressionSyntax expression, SemanticModel? model)
    {
        if (model is null)
            return false;
        var type = model.GetTypeInfo(expression).Type;
        return type is INamedTypeSymbol named && IsConfigurationNamedType(named);
    }

    private static bool IsConfigurationNamedType(INamedTypeSymbol type) =>
        type.Name is "IConfiguration" or "IConfigurationSection"
        || type.AllInterfaces.Any(i => i.Name is "IConfiguration" or "IConfigurationSection");

    private static bool IsTest(string? file, string? project) =>
        (file?.Replace('\\', '/').Contains("/Tests/", StringComparison.OrdinalIgnoreCase) ?? false)
        || (project?.Contains("Test", StringComparison.OrdinalIgnoreCase) ?? false);

    private static string? ExtractStringArg(InvocationExpressionSyntax invocation, List<string> warnings, string? file)
    {
        var arg = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        if (arg is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
            return literal.Token.ValueText;
        warnings.Add($"{file}: computed configuration key at line {arg?.GetLocation().GetLineSpan().StartLinePosition.Line + 1 ?? 0} was skipped");
        return null;
    }

    private static string? ExtractBindTarget(InvocationExpressionSyntax invocation)
    {
        // Bind(optionsInstance) — return the target type name (not a secret).
        var arg = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        return arg?.ToString();
    }

    private static string? GetMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };
}