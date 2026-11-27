namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Central registry of memory-held analysis artifacts. Services register a loader predicate, a size
/// estimate, and a release action. The memory governor uses the recorded last-access time to evict
/// least-recently-used artifacts so the host returns to a low idle footprint.
/// </summary>
public sealed class AnalysisMemoryRegistry(TimeProvider timeProvider)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public void Register(string key, Func<bool> isLoaded, Func<long> size, Action release)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(isLoaded);
        ArgumentNullException.ThrowIfNull(size);
        ArgumentNullException.ThrowIfNull(release);

        lock (_gate)
        {
            _entries[key] = new Entry(isLoaded, size, release, timeProvider.GetUtcNow());
        }
    }

    public void Touch(string key)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                entry.LastAccessedUtc = timeProvider.GetUtcNow();
                entry.AccessCount++;
            }
        }
    }

    public IReadOnlyList<EntrySnapshot> Snapshot()
    {
        lock (_gate)
        {
            return _entries
                .Select(pair => new EntrySnapshot(
                    pair.Key,
                    SafeSize(pair.Value),
                    pair.Value.LastAccessedUtc,
                    pair.Value.AccessCount,
                    SafeLoaded(pair.Value)))
                .ToList();
        }
    }

    public long TotalEstimatedBytes => Snapshot().Where(e => e.IsLoaded).Sum(e => e.EstimatedBytes);

    public bool Release(string key)
    {
        Entry? entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out entry))
                return false;
        }

        return TryRelease(entry);
    }

    public int ReleaseAll()
    {
        var released = 0;
        foreach (var snapshot in Snapshot().Where(e => e.IsLoaded))
        {
            if (Release(snapshot.Key))
                released++;
        }

        return released;
    }

    public int ReleaseIdle(DateTimeOffset idleBefore)
    {
        var released = 0;
        foreach (var snapshot in Snapshot()
                     .Where(e => e.IsLoaded && e.LastAccessedUtc < idleBefore)
                     .OrderBy(e => e.LastAccessedUtc))
        {
            if (Release(snapshot.Key))
                released++;
        }

        return released;
    }

    public int ReleaseLeastRecentlyUsed(long targetBytes, DateTimeOffset? olderThan = null)
    {
        var released = 0;
        foreach (var snapshot in Snapshot()
                     .Where(e => e.IsLoaded)
                     .Where(e => olderThan is null || e.LastAccessedUtc < olderThan)
                     .OrderBy(e => e.LastAccessedUtc))
        {
            if (TotalEstimatedBytes <= targetBytes)
                break;
            if (Release(snapshot.Key))
                released++;
        }

        return released;
    }

    public bool ReleaseOneLeastRecentlyUsed()
    {
        var candidate = Snapshot()
            .Where(e => e.IsLoaded)
            .OrderBy(e => e.LastAccessedUtc)
            .FirstOrDefault();

        return candidate is not null && Release(candidate.Key);
    }

    private static bool TryRelease(Entry entry)
    {
        try
        {
            if (!SafeLoaded(entry))
                return false;
            entry.Release();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool SafeLoaded(Entry entry)
    {
        try { return entry.IsLoaded(); }
        catch { return false; }
    }

    private static long SafeSize(Entry entry)
    {
        try { return entry.Size(); }
        catch { return 0; }
    }

    public sealed record EntrySnapshot(
        string Key,
        long EstimatedBytes,
        DateTimeOffset LastAccessedUtc,
        long AccessCount,
        bool IsLoaded);

    private sealed class Entry(Func<bool> isLoaded, Func<long> size, Action release, DateTimeOffset now)
    {
        public Func<bool> IsLoaded { get; } = isLoaded;
        public Func<long> Size { get; } = size;
        public Action Release { get; } = release;
        public DateTimeOffset LastAccessedUtc { get; set; } = now;
        public long AccessCount { get; set; }
    }
}
