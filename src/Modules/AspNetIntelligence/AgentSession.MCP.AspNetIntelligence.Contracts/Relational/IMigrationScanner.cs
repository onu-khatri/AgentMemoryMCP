namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public interface IMigrationScanner
{
    IReadOnlyList<MigrationInfo> Scan();
}