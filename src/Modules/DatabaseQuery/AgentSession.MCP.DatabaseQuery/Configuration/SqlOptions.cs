namespace AgentSession.MCP.DatabaseQuery.Configuration;

public sealed class SqlOptions
{
    public const string Section = "Sql";

    public string ServerOverride { get; set; } = string.Empty;

    /// <summary>Connection string supplied by the consumer. When empty, the MCP host falls back to the <c>MSSQL_CONNECTION_STRING</c> environment variable.</summary>
    public string? ConnectionString { get; set; }

    public bool TestDatabaseConfirmed { get; set; }

    public string TestDatabaseNamePattern { get; set; } = string.Empty;

    public int DataQueryMaxRows { get; set; } = 100;

    public int DataQueryTimeoutSeconds { get; set; } = 30;

    /// <summary>Maximum page size for the migration list tool.</summary>
    public int MigrationPageMaxRows { get; set; } = 100;

    /// <summary>
    /// Comma-separated destructive command keywords (e.g. INSERT,UPDATE) that the server is allowed to
    /// run despite the default read-only gate. Anything not listed here is blocked. Empty = read-only SELECT.
    /// </summary>
    public string AllowedDestructiveCommands { get; set; } = string.Empty;

    // Blocklist semantics: a table listed here is denied for data queries.
    // An empty list means "allow every table". Owned by the application, not this MCP server.
    public List<string> QueryTableBlocklist { get; set; } = [];
}