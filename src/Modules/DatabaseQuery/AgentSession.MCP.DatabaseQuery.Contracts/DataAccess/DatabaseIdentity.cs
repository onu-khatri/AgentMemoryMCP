namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public sealed record DatabaseIdentity(string Server, string Catalog, bool UsesIntegratedSecurity);