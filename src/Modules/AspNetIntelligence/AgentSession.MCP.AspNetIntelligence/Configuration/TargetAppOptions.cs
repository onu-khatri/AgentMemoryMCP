namespace AgentSession.MCP.AspNetIntelligence.Configuration;

public sealed class TargetAppOptions
{
    public const string Section = "TargetApp";

    public string SolutionRoot { get; set; } = string.Empty;

    public string AppConfigPath { get; set; } = string.Empty;

    public string ControllersPath { get; set; } = string.Empty;

    public string MigrationsPath { get; set; } = string.Empty;

    public string SwaggerBaseUrl { get; set; } = string.Empty;

    public string ExecutionBaseUrl { get; set; } = string.Empty;

    public List<string> SwaggerGroups { get; set; } = [];
}