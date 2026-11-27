using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>Builds a solution/project overview from the loaded workspace metadata.</summary>
public sealed class SolutionOverviewService(IOptions<TargetAppOptions> options, SolutionWorkspace workspace, AnalysisReadinessService? readiness = null)
{
    private readonly TargetAppOptions _options = options.Value;
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly AnalysisReadinessService? _readiness = readiness;

    public Task<SolutionOverviewDto> GetOverviewAsync(string? projectFilter, CancellationToken ct) =>
        GetOverviewAsync(projectFilter, includeReadiness: false, ct);

    public async Task<SolutionOverviewDto> GetOverviewAsync(string? projectFilter, bool includeReadiness, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // No solution root → no projects to report (do not surface the fallback "Consumer" project).
        if (!Directory.Exists(_options.SolutionRoot))
            return new SolutionOverviewDto(_options.SolutionRoot, [], []);

        // Discovery-only: project metadata comes from csproj inspection, never a source parse.
        var infos = _workspace.GetProjectInfos();
        var warnings = new List<string>();

        var projects = new List<ProjectOverviewDto>();
        foreach (var discovery in infos)
        {
            var info = discovery.Info;
            if (!string.IsNullOrWhiteSpace(projectFilter)
                && !info.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase)
                && !(info.AssemblyName?.Contains(projectFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                continue;

            // Resolve reference paths to assembly names where possible.
            var references = discovery.ProjectReferencePaths
                .Select(p => Path.GetFileNameWithoutExtension(p))
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

            projects.Add(new ProjectOverviewDto(
                info.Name,
                info.AssemblyName ?? info.Name,
                info.CompilationOptions?.OutputKind == OutputKind.ConsoleApplication ? "Exe" : "Library",
                discovery.TargetFramework,
                info.FilePath ?? string.Empty,
                references));
        }

        if (projects.Count == 0 && !string.IsNullOrWhiteSpace(projectFilter))
            warnings.Add($"no projects matched filter '{projectFilter}'");

        var overview = new SolutionOverviewDto(
            _options.SolutionRoot,
            projects.OrderBy(p => p.Name, StringComparer.Ordinal).ToList(),
            warnings);

        if (includeReadiness && _readiness is not null)
        {
            var readinessResult = await _readiness.GetAsync(projectFilter, ct);
            overview = overview with { Readiness = readinessResult };
            warnings.AddRange(readinessResult.Warnings);
            overview = overview with { Warnings = warnings };
        }

        return overview;
    }
}
