namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public sealed record ConnectionResolution(string? ConnectionString, DatabaseIdentity? Identity, string? Error)
{
    public bool IsResolved => ConnectionString is not null;
    public static ConnectionResolution Resolved(string connectionString, DatabaseIdentity identity) =>
        new(connectionString, identity, null);
    public static ConnectionResolution Unavailable(string error) => new(null, null, error);
}