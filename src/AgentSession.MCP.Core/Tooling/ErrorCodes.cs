namespace AgentSession.MCP.Core.Tooling;

public static class ErrorCodes
{
    public const string NotFound = "not_found";
    public const string AmbiguousContext = "ambiguous_context";
    public const string DatabaseUnavailable = "database_unavailable";
    public const string StaleCatalog = "stale_catalog";
    public const string NotAuthorized = "not_authorized";
    public const string ApprovalRequired = "approval_required";
    public const string InvalidFilter = "invalid_filter";
    public const string InvalidRoute = "invalid_route";
    public const string InvalidStatement = "invalid_statement";
    public const string ForbiddenByPolicy = "forbidden_by_policy";
    public const string ObjectNotFound = "object_not_found";
    public const string UnsupportedProvider = "unsupported_provider";
    public const string SnapshotMissing = "snapshot_missing";
    public const string SourceUnavailable = "source_unavailable";
    public const string TestDatabaseNotConfirmed = "test_database_not_confirmed";
    public const string QueryFailed = "query_failed";
    public const string QueryTimeout = "query_timeout";
    public const string NotConfigured = "not_configured";
}