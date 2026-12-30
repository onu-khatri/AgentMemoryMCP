namespace AgentSession.MCP.AspNetIntelligence.Configuration;

public sealed class McpServerOptions
{
    public const string Section = "McpServer";

    public string Urls { get; set; } = "http://127.0.0.1:5100";

    public int PageSizeDefault { get; set; } = 25;

    public int PageSizeMax { get; set; } = 100;

    public int MaxDepth { get; set; } = 3;

    // Negative values behave as 0: the bounded body is empty and Truncated is true.
    public int ResponseMaxBytes { get; set; } = 262144;

    // Directory for non-inline response payload files (data, multipart, files, stream). Empty = not configured.
    public string ResponseOutputDirectory { get; set; } = string.Empty;

    public int ApiCatalogTtlSeconds { get; set; } = 60;

    public int SnapshotTtlSeconds { get; set; } = 300;

    public int LiveSqlTtlSeconds { get; set; } = 30;

    public int MigrationsTtlSeconds { get; set; } = 30;

    // Upper bound on tables described during a snapshot-vs-live comparison.
    // Whole-schema comparisons describe every snapshot table, so the work is
    // bounded and reported via a warning instead of letting the request time out.
    public int MaxTablesToCompare { get; set; } = 1000;

    // Bounded concurrency for the per-table catalog reads used by schema drift.
    public int SchemaCompareConcurrency { get; set; } = 8;
}