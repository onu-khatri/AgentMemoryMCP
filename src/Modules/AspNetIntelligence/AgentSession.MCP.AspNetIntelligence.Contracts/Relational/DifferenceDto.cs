namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public sealed record DifferenceDto(string Kind, string Object, string? Expected, string? Actual,
    string Severity, string Confidence, string Explanation, string Recommendation);