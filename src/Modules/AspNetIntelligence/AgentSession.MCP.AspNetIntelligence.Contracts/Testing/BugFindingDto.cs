namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record BugFindingDto(string Endpoint, string Severity, string Expected, string Actual, string ReproSteps, string Recommendation);