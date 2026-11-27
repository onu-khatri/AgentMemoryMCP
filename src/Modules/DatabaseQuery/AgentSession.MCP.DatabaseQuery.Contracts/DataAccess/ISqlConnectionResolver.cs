namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public interface ISqlConnectionResolver
{
    ConnectionResolution Resolve();
}