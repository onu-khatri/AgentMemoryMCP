namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public interface ISnapshotParser
{
    SnapshotModel? Parse();
}