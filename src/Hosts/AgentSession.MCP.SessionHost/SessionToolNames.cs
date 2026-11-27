namespace AgentSession.MCP.SessionHost;

/// <summary>
/// Single source of truth for session tool names, shared by the MCP surface
/// (McpServerTool Name + invocation key) and the capability registration descriptor.
/// </summary>
public static class SessionToolNames
{
    public const string CreateOrActivateSession = "create_or_activate_session";
    public const string ListAgentSessions = "list_agent_sessions";
    public const string AppendAgentMemory = "append_agent_memory";
    public const string CoordinateAgentTask = "coordinate_agent_task";
    public const string ResumeAgentSession = "resume_agent_session";
    public const string CheckpointAgentSession = "checkpoint_agent_session";
}