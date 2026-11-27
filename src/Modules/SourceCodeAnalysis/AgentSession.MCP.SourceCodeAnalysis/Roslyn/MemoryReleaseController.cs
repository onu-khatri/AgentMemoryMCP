using System.Runtime;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Releases registered analysis artifacts and optionally runs a single compacting collection so the
/// freed object graph (and large Roslyn arrays) returns to the OS promptly.
/// </summary>
public sealed class MemoryReleaseController(
    AnalysisMemoryRegistry registry,
    IOptions<SourceCodeAnalysisOptions> options)
{
    private readonly AnalysisMemoryRegistry _registry = registry;
    private readonly SourceCodeAnalysisOptions _options = options.Value;

    public int ReleaseAll()
    {
        var released = _registry.ReleaseAll();
        Collect(released > 0);
        return released;
    }

    public bool Release(string key)
    {
        var released = _registry.Release(key);
        Collect(released);
        return released;
    }

    public int ReleaseIdle(DateTimeOffset idleBefore)
    {
        var released = _registry.ReleaseIdle(idleBefore);
        Collect(released > 0);
        return released;
    }

    public int ReleaseLeastRecentlyUsed(long targetBytes, DateTimeOffset? olderThan = null)
    {
        var released = _registry.ReleaseLeastRecentlyUsed(targetBytes, olderThan);
        Collect(released > 0);
        return released;
    }

    public void Collect(bool somethingReleased)
    {
        if (!somethingReleased || !_options.ForceGcAfterRelease)
            return;

        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
    }
}
