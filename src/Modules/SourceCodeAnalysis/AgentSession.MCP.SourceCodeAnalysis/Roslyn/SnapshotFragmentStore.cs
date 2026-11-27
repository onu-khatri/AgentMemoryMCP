using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

public sealed record FragmentRecord(
    string Name,
    string RelativePath,
    string Kind,
    long Size,
    string Sha256);

public sealed record SnapshotManifest(
    int SchemaVersion,
    string SnapshotId,
    DateTimeOffset? WarmupStartedAtUtc,
    DateTimeOffset? WarmupCompletedAtUtc,
    string Status,
    IReadOnlyList<FragmentRecord> Fragments);

public sealed record ProjectFragmentEntry(
    string Name,
    string AssemblyName,
    string OutputType,
    string? TargetFramework,
    string? Path,
    IReadOnlyList<string> ProjectReferences);

public sealed record ProjectFragment(
    string SnapshotId,
    IReadOnlyList<ProjectFragmentEntry> Projects,
    IReadOnlyList<string> SourceFiles);

public sealed record SymbolFragmentEntry(
    string Name,
    string Kind,
    string Namespace,
    string ContainingType,
    string Signature,
    string Accessibility,
    string Modifiers,
    string File,
    int Line,
    int Column,
    string SymbolKey,
    string? Project,
    string? Assembly,
    string? DocumentationId);

public sealed record SymbolFragment(
    string SnapshotId,
    string? ProjectFilter,
    IReadOnlyList<SymbolFragmentEntry> Symbols);

/// <summary>
/// Persists rehydratable analysis artifacts as fragments under the consumer repository's
/// <c>.tmp/sca</c> folder. Large fragments are Brotli-compressed and every write is atomic. Reads
/// never throw: an absent, corrupt, or stale fragment simply means the caller rebuilds on demand.
/// </summary>
public sealed class SnapshotFragmentStore
{
    public const int CurrentSchemaVersion = 1;

    private const int CompressionThresholdBytes = 64 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly string _solutionRoot;
    private readonly bool _enabled;
    private readonly int _retention;

    public SnapshotFragmentStore(
        IOptions<TargetAppOptions> targetOptions,
        IOptions<SourceCodeAnalysisOptions> analysisOptions)
    {
        var root = targetOptions.Value.SolutionRoot;
        _solutionRoot = string.IsNullOrWhiteSpace(root) ? string.Empty : Path.GetFullPath(root);
        _enabled = analysisOptions.Value.EnableSnapshotFragments;
        _retention = Math.Clamp(analysisOptions.Value.SnapshotFragmentRetention, 1, 50);
    }

    public bool Enabled => _enabled && !string.IsNullOrEmpty(_solutionRoot) && Directory.Exists(_solutionRoot);

    public string Root => string.IsNullOrEmpty(_solutionRoot) ? string.Empty : Path.Combine(_solutionRoot, ".tmp", "sca");

    private string ManifestPath => Path.Combine(Root, "manifest.json");

    public SnapshotManifest? TryReadManifest()
    {
        if (!Enabled || !File.Exists(ManifestPath))
            return null;

        try
        {
            var json = File.ReadAllText(ManifestPath);
            return JsonSerializer.Deserialize<SnapshotManifest>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void WriteManifest(SnapshotManifest manifest)
    {
        if (!Enabled)
            return;

        WriteAtomic(ManifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions));
    }

    public bool IsComplete(string snapshotId)
    {
        var manifest = TryReadManifest();
        return manifest is not null
               && manifest.SchemaVersion == CurrentSchemaVersion
               && string.Equals(manifest.SnapshotId, snapshotId, StringComparison.Ordinal)
               && manifest.WarmupCompletedAtUtc is not null
               && string.Equals(manifest.Status, "ready", StringComparison.Ordinal);
    }

    public FragmentRecord SaveFragment<T>(string snapshotId, string name, string kind, T value)
    {
        if (!Enabled)
            return new FragmentRecord(name, string.Empty, kind, 0, string.Empty);

        var json = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        var compressed = json.Length >= CompressionThresholdBytes;
        var payload = compressed ? Compress(json) : json;
        var fileName = Sanitize(name) + ".json" + (compressed ? ".br" : string.Empty);
        var directory = Path.Combine(Root, "snapshots", Sanitize(snapshotId));
        var fullPath = Path.Combine(directory, fileName);
        WriteAtomic(fullPath, payload);

        return new FragmentRecord(
            name,
            Path.GetRelativePath(Root, fullPath).Replace('\\', '/'),
            kind,
            payload.Length,
            Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
    }

    public T? TryLoadFragment<T>(string snapshotId, string name)
    {
        if (!Enabled)
            return default;

        var manifest = TryReadManifest();
        if (manifest is null
            || manifest.SchemaVersion != CurrentSchemaVersion
            || !string.Equals(manifest.SnapshotId, snapshotId, StringComparison.Ordinal))
            return default;

        var record = manifest.Fragments.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        if (record is null || string.IsNullOrEmpty(record.RelativePath))
            return default;

        var fullPath = Path.Combine(Root, record.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fullPath))
            return default;

        try
        {
            var payload = File.ReadAllBytes(fullPath);
            var json = fullPath.EndsWith(".br", StringComparison.OrdinalIgnoreCase) ? Decompress(payload) : payload;
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch
        {
            return default;
        }
    }

    public FragmentRecord SaveReadiness(string snapshotId, AnalysisReadinessDto readiness) =>
        SaveFragment(snapshotId, "readiness", "readiness", readiness);

    public AnalysisReadinessDto? TryLoadReadiness(string snapshotId) =>
        TryLoadFragment<AnalysisReadinessDto>(snapshotId, "readiness");

    public FragmentRecord SaveProjects(string snapshotId, ProjectFragment projects) =>
        SaveFragment(snapshotId, "projects", "projects", projects);

    public ProjectFragment? TryLoadProjects(string snapshotId) =>
        TryLoadFragment<ProjectFragment>(snapshotId, "projects");

    public FragmentRecord SaveSymbols(string snapshotId, SymbolFragment symbols) =>
        SaveFragment(snapshotId, "symbols", "symbols", symbols);

    public SymbolFragment? TryLoadSymbols(string snapshotId) =>
        TryLoadFragment<SymbolFragment>(snapshotId, "symbols");

    public void PruneSnapshots()
    {
        if (!Enabled)
            return;

        var snapshotsRoot = Path.Combine(Root, "snapshots");
        if (!Directory.Exists(snapshotsRoot))
            return;

        var current = TryReadManifest()?.SnapshotId;
        var currentFolder = Sanitize(current ?? string.Empty);
        var stale = Directory.GetDirectories(snapshotsRoot)
            .OrderByDescending(Directory.GetLastWriteTimeUtc)
            .Skip(_retention)
            .Where(d => !string.Equals(Path.GetFileName(d), currentFolder, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var directory in stale)
        {
            try { Directory.Delete(directory, recursive: true); }
            catch { }
        }
    }

    public static string Sanitize(string value) =>
        value.Replace(':', '_').Replace('/', '_').Replace('\\', '_');

    private static void WriteAtomic(string path, byte[] payload)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = path + ".tmp";
        File.WriteAllBytes(tempPath, payload);
        File.Move(tempPath, path, overwrite: true);
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            brotli.Write(data);
        return output.ToArray();
    }

    private static byte[] Decompress(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        brotli.CopyTo(output);
        return output.ToArray();
    }
}
