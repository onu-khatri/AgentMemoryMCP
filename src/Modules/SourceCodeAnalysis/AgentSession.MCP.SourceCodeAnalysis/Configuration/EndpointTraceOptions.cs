namespace AgentSession.MCP.SourceCodeAnalysis.Configuration;

/// <summary>
/// Configuration for endpoint execution tracing, including bounds and the user-supplied list of
/// file/folder patterns to ignore (a comma-separated glob list matched against full paths).
/// </summary>
public sealed class EndpointTraceOptions
{
    public const string Section = "EndpointTrace";

    /// <summary>
    /// Comma-separated glob patterns identifying files or folders to exclude from
    /// endpoint execution traces (matched against normalized, forward-slash paths).
    /// Wildcards: <c>*</c> matches any sequence of characters, <c>?</c> matches a single character.
    /// Examples: <c>*Migration*,*.auto.cs,*Tests*</c>.
    /// </summary>
    public string IgnorePaths { get; set; } = string.Empty;

    /// <summary>Maximum number of nodes returned by a single trace.</summary>
    public int MaxNodes { get; set; } = 200;

    /// <summary>Maximum number of edges returned by a single trace.</summary>
    public int MaxEdges { get; set; } = 250;

    /// <summary>Maximum number of database operations attached to a trace.</summary>
    public int MaxDatabaseOperations { get; set; } = 40;

    /// <summary>Maximum depth of transitive service resolution from the controller action.</summary>
    public int MaxServiceDepth { get; set; } = 3;
}