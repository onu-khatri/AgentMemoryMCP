using System.Text.Json;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Persists a rehydratable source index under the consumer repository's <c>.tmp/sca</c> folder
/// (resolved from <see cref="AgentSession.MCP.AspNetIntelligence.Configuration.TargetAppOptions.SolutionRoot"/>).
/// The index captures project discovery metadata and the ordered source-file list keyed by the
/// workspace fingerprint so a cold restart can skip re-parsing csproj files and re-walking the tree.
/// All operations degrade gracefully: an absent, stale, or unwritable index simply means a fresh discovery.
/// </summary>
internal sealed class SolutionIndexStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
    };

    private readonly string _solutionRoot;

    public SolutionIndexStore(string solutionRoot)
    {
        _solutionRoot = string.IsNullOrWhiteSpace(solutionRoot) ? string.Empty : Path.GetFullPath(solutionRoot);
    }

    public const int CurrentSchemaVersion = 2;

    public sealed record ProjectRecord(
        string Name,
        string AssemblyName,
        string OutputType,
        string? TargetFramework,
        string? FilePath,
        string[] ProjectReferencePaths,
        ProjectLoadInfo? Load = null);

    public sealed record IndexRecord(
        string Fingerprint,
        List<ProjectRecord> Projects,
        List<string> SourceFiles,
        int SchemaVersion = 1);

    public string IndexRoot => Path.Combine(_solutionRoot, ".tmp", "sca");

    private string IndexPath => Path.Combine(IndexRoot, "index.json");

    public IndexRecord? TryLoad(string fingerprint)
    {
        if (string.IsNullOrEmpty(_solutionRoot) || !Directory.Exists(_solutionRoot))
            return null;

        try
        {
            if (!File.Exists(IndexPath))
                return null;

            var json = File.ReadAllText(IndexPath);
            var record = JsonSerializer.Deserialize<IndexRecord>(json, JsonOptions);
            return record is not null
                   && record.SchemaVersion == CurrentSchemaVersion
                   && string.Equals(record.Fingerprint, fingerprint, StringComparison.Ordinal)
                ? record
                : null;
        }
        catch
        {
            return null;
        }
    }

    public void Save(IndexRecord record)
    {
        if (string.IsNullOrEmpty(_solutionRoot) || !Directory.Exists(_solutionRoot))
            return;

        try
        {
            Directory.CreateDirectory(IndexRoot);
            var json = JsonSerializer.Serialize(record, JsonOptions);
            var tempPath = IndexPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, IndexPath, overwrite: true);
        }
        catch
        {
            // Index persistence is best-effort; a failed write must never fail a query.
        }
    }
}