namespace AgentSession.MCP.SourceCodeAnalysis.Configuration;

public sealed class CodeSearchOptions
{
    public const string Section = "CodeSearch";

    public int MaxSearchResults { get; set; } = 50;

    public int MaxReferences { get; set; } = 200;

    public int ResponseMaxBytes { get; set; } = 262144;
}