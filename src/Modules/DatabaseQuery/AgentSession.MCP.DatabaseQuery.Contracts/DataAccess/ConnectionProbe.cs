namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public sealed record ConnectionProbe(bool Reachable, string? Error)
{
    public static ConnectionProbe Ok() => new(true, null);

    public static ConnectionProbe Unreachable(string? error = null) => new(false, error);
}