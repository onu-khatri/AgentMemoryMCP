namespace AgentSession.MCP.AspNetIntelligence.Configuration;

public sealed class DockerOptions
{
    public const string Section = "Docker";

    /// <summary>
    /// Directory containing the hosted app's docker-compose.yml. Accepts an absolute path,
    /// or a name/relative path resolved against <c>TargetApp:SolutionRoot</c>.
    /// </summary>
    public string ComposeProjectPath { get; set; } = string.Empty;

    public int LogTailDefault { get; set; } = 200;

    public int LogTailMax { get; set; } = 10000;

    public int ContextMax { get; set; } = 50;

    public int ResponseMaxBytes { get; set; } = 262144;

    public int ProcessTimeoutSeconds { get; set; } = 30;
}