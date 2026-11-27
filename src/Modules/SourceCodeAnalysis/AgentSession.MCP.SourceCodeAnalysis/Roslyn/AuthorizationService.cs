using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Collects authorization metadata ([Authorize], [AllowAnonymous], policies, roles) for
/// endpoints, accounting for controller-level attributes.
/// </summary>
public sealed class AuthorizationService(SolutionWorkspace workspace, IControllerScanner controllerScanner)
{
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly IControllerScanner _controllerScanner = controllerScanner;

    public async Task<EndpointAuthorizationResultDto> GetAuthorizationAsync(string? routeFilter, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var endpoints = new List<EndpointAuthorizationDto>();
        var warnings = new List<string>();

        // Scan controllers for [Authorize]/[AllowAnonymous] at class + method level.
        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;

            foreach (var classDecl in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var classAuthorize = HasAttribute(classDecl, "Authorize");
                var classAllowAnonymous = HasAttribute(classDecl, "AllowAnonymous");
                var classPolicies = GetAttributeArgs(classDecl, "Authorize", "Policy");
                var classRoles = GetAttributeArgs(classDecl, "Authorize", "Roles");

                foreach (var method in classDecl.Members.OfType<MethodDeclarationSyntax>())
                {
                    var verb = method.AttributeLists.SelectMany(a => a.Attributes)
                        .Select(a => a.Name.ToString())
                        .FirstOrDefault(n => n.StartsWith("Http", StringComparison.Ordinal));
                    if (verb is null)
                        continue;

                    var route = GetRoute(classDecl, method, verb);
                    if (!string.IsNullOrWhiteSpace(routeFilter)
                        && !route.Contains(routeFilter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var methodAuthorize = HasAttribute(method, "Authorize");
                    var methodAllowAnonymous = HasAttribute(method, "AllowAnonymous");
                    var policies = GetAttributeArgs(method, "Authorize", "Policy")
                        .Concat(classPolicies).Distinct().ToList();
                    var roles = GetAttributeArgs(method, "Authorize", "Roles")
                        .Concat(classRoles).Distinct().ToList();

                    endpoints.Add(new EndpointAuthorizationDto(
                        verb switch { "HttpGet" => "GET", "HttpPost" => "POST", "HttpPut" => "PUT", "HttpPatch" => "PATCH", "HttpDelete" => "DELETE", _ => "GET" },
                        route,
                        classAuthorize || methodAuthorize,
                        classAllowAnonymous || methodAllowAnonymous,
                        policies,
                        roles,
                        EvidenceKind.ConfirmedStatic,
                        classAuthorize && !methodAuthorize ? "authorization inherited from controller" : null));
                }
            }
        }

        if (endpoints.Count == 0)
            warnings.Add("no endpoints with authorization metadata found");

        return new EndpointAuthorizationResultDto(endpoints, warnings);
    }

    private static bool HasAttribute(MemberDeclarationSyntax member, string name) =>
        member.AttributeLists.SelectMany(a => a.Attributes).Any(a => a.Name.ToString() == name);

    private static IReadOnlyList<string> GetAttributeArgs(MemberDeclarationSyntax member, string attributeName, string argName)
    {
        var result = new List<string>();
        foreach (var attr in member.AttributeLists.SelectMany(a => a.Attributes))
        {
            if (attr.Name.ToString() != attributeName)
                continue;
            foreach (var arg in attr.ArgumentList?.Arguments ?? [])
            {
                if (arg.NameEquals?.Name.Identifier.Text == argName || arg.ToString().Contains(argName, StringComparison.Ordinal))
                    result.Add(arg.Expression.ToString().Trim('"'));
            }
        }
        return result;
    }

    private static string GetRoute(ClassDeclarationSyntax classDecl, MethodDeclarationSyntax method, string verb)
    {
        var classRoute = classDecl.AttributeLists.SelectMany(a => a.Attributes)
            .FirstOrDefault(a => a.Name.ToString() == "Route")?
            .ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim('"') ?? string.Empty;
        var action = method.AttributeLists.SelectMany(a => a.Attributes)
            .FirstOrDefault(a => a.Name.ToString() == verb)?
            .ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim('"') ?? string.Empty;
        return string.IsNullOrEmpty(action) ? classRoute : $"{classRoute}/{action}";
    }
}