namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record DbContextInfoDto(string Name, string Role, string DerivedFrom, bool Loaded, string Confidence);