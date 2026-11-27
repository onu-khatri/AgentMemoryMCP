using System.Collections.Concurrent;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Reports whether semantic analysis can be trusted for the current snapshot. Never returns an
/// empty "ok" when reference resolution or compilation failed. Results are cached per snapshot and
/// per optional project filter; project compilations are bounded-parallel and shared with the
/// workspace cache.
/// </summary>
public sealed class AnalysisReadinessService(
    IOptions<TargetAppOptions> options,
    SolutionWorkspace workspace,
    AnalysisMemoryRegistry? memoryRegistry = null,
    SnapshotFragmentStore? fragments = null)
{
    private static readonly HashSet<string> InfrastructureDiagnosticIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "CS0009", "CS1704", "CS0012", "CS0518", "CS1705", "CS1701"
    };

    private readonly TargetAppOptions _options = options.Value;
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly AnalysisMemoryRegistry? _memoryRegistry = memoryRegistry;
    private readonly SnapshotFragmentStore? _fragments = fragments;
    private readonly object _gate = new();
    private readonly Dictionary<string, Task<AnalysisReadinessDto>> _cache = new(StringComparer.Ordinal);
    private bool _registered;

    public AnalysisReadinessDto GetBasicStatus() => new(
        AnalysisStatuses.Ok,
        _workspace.GetSnapshotId(), 0, 0, 0, 0, "unknown", "unknown", _workspace.Warnings);

    public Task<AnalysisReadinessDto> GetAsync(CancellationToken ct) => GetAsync(projectFilter: null, ct);

    public Task<AnalysisReadinessDto> GetAsync(string? projectFilter, CancellationToken ct)
    {
        EnsureRegistered();
        var snapshot = _workspace.GetSnapshotId();
        var key = $"{snapshot}|{projectFilter}";
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                _memoryRegistry?.Touch("readiness");
                return cached;
            }
        }

        if (!_workspace.IsSnapshotLoaded
            && _fragments is { Enabled: true }
            && _fragments.TryLoadReadiness(snapshot) is { } persisted)
        {
            lock (_gate)
                _cache[key] = Task.FromResult(persisted);
            _memoryRegistry?.Touch("readiness");
            return Task.FromResult(persisted);
        }

        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;
            var task = BuildAsync(snapshot, projectFilter, ct);
            _cache[key] = task;
            _ = task.ContinueWith(
                completed =>
                {
                    if (!completed.IsFaulted && !completed.IsCanceled)
                        return;
                    lock (_gate)
                    {
                        if (_cache.TryGetValue(key, out var existing) && ReferenceEquals(existing, task))
                            _cache.Remove(key);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return task;
        }
    }

    public void ReleaseCache()
    {
        lock (_gate)
            _cache.Clear();
    }

    private void EnsureRegistered()
    {
        if (_registered || _memoryRegistry is null)
            return;
        _registered = true;
        _memoryRegistry.Register(
            "readiness",
            () =>
            {
                lock (_gate)
                    return _cache.Count > 0;
            },
            () =>
            {
                lock (_gate)
                    return _cache.Count * 1024L;
            },
            ReleaseCache);
    }


    private async Task<AnalysisReadinessDto> BuildAsync(string snapshot, string? projectFilter, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.SolutionRoot) || !Directory.Exists(_options.SolutionRoot))
        {
            return new AnalysisReadinessDto(
                AnalysisStatuses.Unavailable, snapshot, 0, 0, 0, 0, "unknown", "unknown",
                [$"solution root '{_options.SolutionRoot}' does not exist"]);
        }

        var solution = await _workspace.GetSolutionAsync(ct);
        var projects = solution.Projects
            .Where(p => string.IsNullOrWhiteSpace(projectFilter)
                        || p.Name.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (projects.Count == 0)
        {
            return new AnalysisReadinessDto(
                AnalysisStatuses.Unavailable, snapshot, 0, 0, 0, 0, "unknown", "unknown",
                [string.IsNullOrWhiteSpace(projectFilter)
                    ? "no projects were discovered under the solution root"
                    : $"no project matched '{projectFilter}'"]);
        }

        var documentCount = projects.Sum(p => p.Documents.Count());
        var warnings = new ConcurrentBag<string>();
        var states = new ConcurrentBag<(int Errors, int Infrastructure)>();

        await Parallel.ForEachAsync(projects, new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 2)
        }, async (project, token) =>
        {
            Compilation? compilation;
            try
            {
                compilation = await _workspace.GetCompilationAsync(project, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"{project.Name}: compilation failed: {ex.Message}");
                states.Add((1, 1));
                return;
            }

            if (compilation is null)
            {
                warnings.Add($"{project.Name}: compilation unavailable");
                states.Add((1, 1));
                return;
            }

            var errors = 0;
            var infrastructure = 0;
            foreach (var diagnostic in compilation.GetDiagnostics(token))
            {
                if (diagnostic.Severity != DiagnosticSeverity.Error)
                    continue;
                errors++;
                if (InfrastructureDiagnosticIds.Contains(diagnostic.Id))
                    infrastructure++;
            }
            states.Add((errors, infrastructure));
        });

        var errorCount = states.Sum(s => s.Errors);
        var infrastructureCount = states.Sum(s => s.Infrastructure);
        var warningsList = warnings.ToList();
        var status = errorCount == 0 ? AnalysisStatuses.Ok : AnalysisStatuses.Degraded;
        if (status == AnalysisStatuses.Degraded)
            warningsList.Insert(0, $"analysis is degraded: {errorCount} compilation error(s), {infrastructureCount} infrastructure error(s)");

        return new AnalysisReadinessDto(
            status,
            snapshot,
            projects.Count,
            documentCount,
            errorCount,
            infrastructureCount,
            "unknown",
            "unknown",
            warningsList);
    }
}
