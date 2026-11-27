using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using System.Collections.Concurrent;

namespace AgentSession.MCP.AspNetIntelligence.Caching;

public sealed class FingerprintStore : IFingerprintStore
{
    private readonly ConcurrentDictionary<string, CacheEntry> _entries = new();

    public void Set(string key, string fingerprint, string data, TimeSpan ttl)
    {
        _entries[key] = new CacheEntry(fingerprint, data, DateTimeOffset.UtcNow.Add(ttl));
    }

    public CacheEntry? Get(string key)
    {
        if (!_entries.TryGetValue(key, out var entry))
        {
            return null;
        }

        if (entry.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            _entries.TryRemove(key, out _);
            return null;
        }

        return entry;
    }

    public int Invalidate(string prefix)
    {
        var removed = 0;
        foreach (var (key, _) in _entries.Where(kv => kv.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList())
        {
            if (_entries.TryRemove(key, out _))
                removed++;
        }
        return removed;
    }

    public IReadOnlyList<FingerprintEntryDto> Snapshot()
    {
        var now = DateTimeOffset.UtcNow;
        var entries = new List<FingerprintEntryDto>();
        foreach (var (key, entry) in _entries)
        {
            if (entry.ExpiresAtUtc <= now)
            {
                _entries.TryRemove(key, out _);
                continue;
            }

            entries.Add(new FingerprintEntryDto(key, entry.Fingerprint, entry.ExpiresAtUtc));
        }

        return entries.OrderBy(e => e.Source, StringComparer.Ordinal).ToList();
    }
}