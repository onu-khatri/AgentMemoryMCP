namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Synthesizes the SDK implicit/global usings that normally live in the excluded <c>obj</c> folder,
/// plus explicit &lt;Using&gt; items. This is required for BCL names such as DateTime and List&lt;&gt;.
/// </summary>
public static class GlobalUsingsProvider
{
    private static readonly string[] BaseUsings =
    [
        "System",
        "System.Collections.Generic",
        "System.IO",
        "System.Linq",
        "System.Net.Http",
        "System.Threading",
        "System.Threading.Tasks"
    ];

    private static readonly string[] WebUsings =
    [
        "System.Net.Http.Json",
        "Microsoft.AspNetCore.Builder",
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Http",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.Extensions.Configuration",
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Hosting",
        "Microsoft.Extensions.Logging"
    ];

    private static readonly string[] WorkerUsings =
    [
        "Microsoft.Extensions.Configuration",
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Hosting",
        "Microsoft.Extensions.Logging"
    ];

    public static IReadOnlyList<string> GetUsings(ProjectLoadInfo project)
    {
        var usings = new List<string>();
        if (project.ImplicitUsings)
        {
            usings.AddRange(BaseUsings);
            if (project.Sdk?.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase) ?? false)
                usings.AddRange(WebUsings);
            if (project.Sdk?.Contains("Microsoft.NET.Sdk.Worker", StringComparison.OrdinalIgnoreCase) ?? false)
                usings.AddRange(WorkerUsings);
        }

        usings.AddRange(project.UsingIncludes);
        var removed = new HashSet<string>(project.UsingRemoves, StringComparer.Ordinal);
        return usings
            .Where(u => !string.IsNullOrWhiteSpace(u) && !removed.Contains(u))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(u => u, StringComparer.Ordinal)
            .ToList();
    }

    public static string BuildSource(ProjectLoadInfo project)
    {
        var usings = GetUsings(project);
        return string.Join(Environment.NewLine, usings.Select(u => $"global using {u};"));
    }
}
