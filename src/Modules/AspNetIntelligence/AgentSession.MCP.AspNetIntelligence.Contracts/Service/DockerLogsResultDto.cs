namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record DockerLogsResultDto(IReadOnlyList<string> Lines, int MatchedCount, bool Truncated)
{
    public static DockerLogsResultDto Empty() => new([], 0, false);
}