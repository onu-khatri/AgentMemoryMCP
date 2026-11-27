using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Catalog;

public sealed class ControllerScanner(IOptions<TargetAppOptions> options) : IControllerScanner
{
    private readonly TargetAppOptions _options = options.Value;

    public IReadOnlyList<RouteEntry> Scan()
    {
        var controllersPath = Path.Combine(_options.SolutionRoot, _options.ControllersPath);
        if (!Directory.Exists(controllersPath))
        {
            return [];
        }

        var result = new List<RouteEntry>();
        foreach (var file in Directory.EnumerateFiles(controllersPath, "*.cs", SearchOption.AllDirectories))
        {
            result.AddRange(ScanFile(file));
        }
        return result;
    }

    private static IEnumerable<RouteEntry> ScanFile(string file)
    {
        var text = File.ReadAllText(file);
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetRoot();
        var result = new List<RouteEntry>();
        foreach (var classDecl in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var controller = classDecl.Identifier.Text;
            var controllerToken = controller.EndsWith("Controller", StringComparison.Ordinal)
                ? controller[..^"Controller".Length]
                : controller;
            var route = classDecl.AttributeLists
                .SelectMany(a => a.Attributes)
                .FirstOrDefault(a => a.Name.ToString() == "Route")?
                .ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim('"');

            var area = classDecl.AttributeLists
                .SelectMany(a => a.Attributes)
                .FirstOrDefault(a => a.Name.ToString() == "Area")?
                .ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim('"');

            var authorize = classDecl.AttributeLists
                .SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString() == "Authorize");

            var allowAnonymous = classDecl.AttributeLists
                .SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString() == "AllowAnonymous");

            var groupAttr = classDecl.AttributeLists
                .SelectMany(a => a.Attributes)
                .FirstOrDefault(a => a.Name.ToString() == "ApiExplorerSettings")?
                .ArgumentList?.Arguments
                .FirstOrDefault(arg => arg.ToString().Contains("GroupName"))?.ToString();

            foreach (var method in classDecl.Members.OfType<MethodDeclarationSyntax>())
            {
                var verb = method.AttributeLists
                    .SelectMany(a => a.Attributes)
                    .Select(a => a.Name.ToString())
                    .FirstOrDefault(n => n.StartsWith("Http", StringComparison.Ordinal));

                if (verb is null)
                {
                    continue;
                }

                var action = method.AttributeLists
                    .SelectMany(a => a.Attributes)
                    .FirstOrDefault(a => a.Name.ToString() == verb)?
                    .ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim('"');

                var httpMethod = verb switch
                {
                    "HttpGet" => "GET",
                    "HttpPost" => "POST",
                    "HttpPut" => "PUT",
                    "HttpPatch" => "PATCH",
                    "HttpDelete" => "DELETE",
                    _ => "GET"
                };

                var resolvedRoute = ResolveTokens(route, controllerToken, method.Identifier.Text, area);
                var resolvedAction = ResolveTokens(action, controllerToken, method.Identifier.Text, area);
                var fullRoute = string.IsNullOrEmpty(action)
                    ? resolvedRoute
                    : $"{resolvedRoute}/{resolvedAction}";
                result.Add(new RouteEntry(controller, httpMethod, NormalizeSlashes(fullRoute), authorize, allowAnonymous, groupAttr));
            }
        }
        return result;
    }

    private static string? ResolveTokens(string? route, string controller, string action, string? area)
    {
        if (route is null)
            return null;

        var resolved = route
            .Replace("[controller]", controller, StringComparison.OrdinalIgnoreCase)
            .Replace("[action]", action, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(area))
            resolved = resolved.Replace("[area]", area, StringComparison.OrdinalIgnoreCase);
        return resolved;
    }

    private static string? NormalizeSlashes(string? route)
    {
        if (route is null)
            return null;

        while (route.Contains("//", StringComparison.Ordinal))
            route = route.Replace("//", "/", StringComparison.Ordinal);
        return route.TrimEnd('/');
    }
}