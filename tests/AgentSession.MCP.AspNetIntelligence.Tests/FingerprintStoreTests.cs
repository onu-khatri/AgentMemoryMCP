using AgentSession.MCP.AspNetIntelligence.Caching;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class FingerprintStoreTests
{
    [Fact]
    public void Snapshot_ReturnsNonExpiredEntriesOrderedBySource()
    {
        var store = new FingerprintStore();
        store.Set("runtime-routes", "fp-routes", "1", TimeSpan.FromMinutes(5));
        store.Set("openapi", "fp-openapi", "2", TimeSpan.FromMinutes(5));

        var snapshot = store.Snapshot();

        Assert.Equal(2, snapshot.Count);
        Assert.Equal("openapi", snapshot[0].Source);
        Assert.Equal("fp-openapi", snapshot[0].Fingerprint);
        Assert.Equal("runtime-routes", snapshot[1].Source);
        Assert.Equal("fp-routes", snapshot[1].Fingerprint);
    }

    [Fact]
    public void Snapshot_PrunesExpiredEntries()
    {
        var store = new FingerprintStore();
        store.Set("openapi", "fp-openapi", "1", TimeSpan.Zero);

        Assert.Empty(store.Snapshot());
    }

    [Fact]
    public void Invalidate_RemovesEntriesUnderPrefix()
    {
        var store = new FingerprintStore();
        store.Set("openapi", "fp-openapi", "1", TimeSpan.FromMinutes(5));
        store.Set("runtime-routes", "fp-routes", "1", TimeSpan.FromMinutes(5));

        store.Invalidate("openapi");

        var snapshot = store.Snapshot();
        Assert.Single(snapshot);
        Assert.Equal("runtime-routes", snapshot[0].Source);
    }

    [Fact]
    public void Invalidate_ReturnsRemovedCount()
    {
        var store = new FingerprintStore();
        store.Set("openapi", "fp-openapi", "1", TimeSpan.FromMinutes(5));
        store.Set("openapi-paths", "fp-paths", "1", TimeSpan.FromMinutes(5));
        store.Set("runtime-routes", "fp-routes", "1", TimeSpan.FromMinutes(5));

        var removed = store.Invalidate("openapi");

        Assert.Equal(2, removed);
    }

    [Fact]
    public void Snapshot_OnEmptyStore_ReturnsEmpty()
    {
        var store = new FingerprintStore();

        Assert.Empty(store.Snapshot());
    }
}