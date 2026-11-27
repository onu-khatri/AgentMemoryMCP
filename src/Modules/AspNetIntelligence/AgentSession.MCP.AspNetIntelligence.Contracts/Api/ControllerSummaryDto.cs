namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record ControllerSummaryDto(string Controller, int ActionCount, string FirstRoute);