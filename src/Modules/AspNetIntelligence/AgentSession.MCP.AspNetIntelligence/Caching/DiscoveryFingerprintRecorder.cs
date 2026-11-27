using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Caching;

public sealed class DiscoveryFingerprintRecorder(FingerprintStore store)
{
    private readonly FingerprintStore _store = store;

    public void RecordOpenApiDocuments(IEnumerable<string> documents)
    {
        var values = documents.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        Set("openapi", values, values.Count);
    }

    public void RecordOpenApiOperations(IReadOnlyList<ApiOperationDto> operations)
    {
        var values = Canonical(operations.Select(o => $"{o.Method} {o.Route}"));
        Set("openapi", values, operations.Count);
    }

    public void RecordRuntimeRoutes(IReadOnlyList<RouteEntry> routes)
    {
        var values = Canonical(routes.Select(r => $"{r.Method} {r.Route}"));
        Set("runtime-routes", values, routes.Count);
    }

    public void RecordSnapshot(SnapshotModel? model)
    {
        if (model is null)
            return;

        Set("ef-snapshot", [model.Fingerprint], model.Tables.Count);
    }

    public void RecordMigrations(IReadOnlyList<MigrationInfo> migrations)
    {
        var values = Canonical(migrations.Select(m => m.Id));
        Set("migrations", values, migrations.Count);
    }

    private void Set(string source, IEnumerable<string> values, int count)
    {
        var list = values.ToList();
        if (list.Count == 0)
            return;

        _store.Set(source, DiscoveryFingerprint.Compute(string.Join('\n', list)), count.ToString(), TimeSpan.FromMinutes(5));
    }

    private static List<string> Canonical(IEnumerable<string> values) =>
        values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
}
