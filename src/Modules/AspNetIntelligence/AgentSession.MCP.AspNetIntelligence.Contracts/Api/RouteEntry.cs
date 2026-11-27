namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record RouteEntry(string Controller, string Method, string Route, bool Authorize, bool AllowAnonymous, string? GroupName);