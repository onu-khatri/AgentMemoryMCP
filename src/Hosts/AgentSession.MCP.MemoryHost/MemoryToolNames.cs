namespace AgentSession.MCP.MemoryHost;

/// <summary>
/// Single source of truth for memory tool names, shared by the MCP surface
/// (McpServerTool Name + invocation key) and the capability registration descriptor.
/// </summary>
public static class MemoryToolNames
{
    public const string Status = "memory_status";
    public const string Remember = "memory_remember";
    public const string Get = "memory_get";
    public const string Update = "memory_update";
    public const string Recall = "memory_recall";
    public const string Delete = "memory_delete";
    public const string Archive = "memory_archive";
    public const string PrepareCompaction = "memory_prepare_compaction";
    public const string CommitCompaction = "memory_commit_compaction";
    public const string Compact = "memory_compact";
    public const string RecordEvent = "memory_record_event";
    public const string RecordOutcome = "memory_record_outcome";
    public const string Supersede = "memory_supersede";
    public const string Retire = "memory_retire";
    public const string Promote = "memory_promote";
    public const string ListReview = "memory_list_review";
    public const string MarkReviewed = "memory_mark_reviewed";
    public const string Cleanup = "memory_cleanup";
    public const string Reindex = "memory_reindex";
    public const string RebuildIndexes = "memory_rebuild_indexes";
}