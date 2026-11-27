namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record SecurityPolicyDto(bool WriteEnabled, bool MutationApprovalRequired, bool DeleteForbidden, bool DdlForbidden, bool LoopbackOnly, bool NoFreeformSql, bool TestDatabaseOnly);