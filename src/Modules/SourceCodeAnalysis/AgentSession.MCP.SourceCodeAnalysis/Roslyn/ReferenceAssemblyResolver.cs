using System.Collections.Concurrent;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

public sealed record ReferenceResolutionResult(
    IReadOnlyList<MetadataReference> References,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Builds a managed-only metadata reference set for one project: target-framework reference packs,
/// NuGet compile assets, explicit references, and project references handled by the workspace.
/// No host AppDomain assemblies and no native DLLs.
/// </summary>
public sealed class ReferenceAssemblyResolver
{
    private static readonly ConcurrentDictionary<string, bool> ManagedCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Version?> VersionCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _dotnetRoot;
    private readonly string _nugetRoot;
    private readonly object _gate = new();
    private readonly Dictionary<string, ReferenceResolutionResult> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ReferenceAssemblyResolver()
    {
        var runtimeDirectory = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var dotnet = new DirectoryInfo(runtimeDirectory).Parent?.Parent?.Parent?.FullName;
        _dotnetRoot = !string.IsNullOrWhiteSpace(dotnet) && Directory.Exists(dotnet)
            ? dotnet
            : Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? @"C:\Program Files\dotnet";
        _nugetRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
    }

    public void ReleaseCache()
    {
        lock (_gate)
            _cache.Clear();
    }

    public ReferenceResolutionResult Resolve(ProjectLoadInfo project)
    {        var key = $"{project.TargetFramework}|{project.ProjectAssetsPath}|{string.Join(';', project.PackageReferences.Select(p => p.Id + p.Version))}";
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
                return cached;
        }

        var paths = new List<string>();
        var warnings = new List<string>(project.Warnings);
        var target = NormalizeTargetFramework(project.TargetFramework);

        AddReferencePack(paths, "Microsoft.NETCore.App.Ref", target, warnings);
        if (RequiresAspNetCore(project))
            AddReferencePack(paths, "Microsoft.AspNetCore.App.Ref", target, warnings);
        if (RequiresWindowsDesktop(project))
            AddReferencePack(paths, "Microsoft.WindowsDesktop.App.Ref", target, warnings);

        AddProjectAssets(paths, project, target, warnings);
        AddPackageFallbacks(paths, project, target, warnings);

        paths.AddRange(project.ReferencePaths.Where(File.Exists));

        var references = BuildManagedReferences(paths, warnings);
        if (references.Count == 0)
        {
            warnings.Add("no reference pack, package asset, or explicit reference was found; falling back to the host runtime");
            AddReferencePack(paths, null, target, warnings, fallbackToRuntime: true);
            references = BuildManagedReferences(paths, warnings);
        }

        var result = new ReferenceResolutionResult(references, warnings.Distinct(StringComparer.Ordinal).ToList());
        lock (_gate)
        {
            _cache[key] = result;
        }
        return result;
    }

    private void AddReferencePack(
        List<string> paths, string? packName, string targetFramework, List<string> warnings,
        bool fallbackToRuntime = false)
    {
        if (fallbackToRuntime)
        {
            var runtime = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
            if (Directory.Exists(runtime))
                paths.AddRange(Directory.GetFiles(runtime, "*.dll", SearchOption.TopDirectoryOnly));
            return;
        }

        if (packName is null)
            return;

        var major = ParseMajor(targetFramework);
        var packRoot = Path.Combine(_dotnetRoot, "packs", packName);
        if (!Directory.Exists(packRoot))
        {
            warnings.Add($"{packName} is not installed under {packRoot}");
            return;
        }

        var version = Directory.GetDirectories(packRoot)
            .Select(d => (Path: d, Version: ParseVersion(Path.GetFileName(d))))
            .Where(v => v.Version is not null)
            .OrderByDescending(v => v.Version)
            .Select(v => v.Path)
            .FirstOrDefault(d => major is null || Path.GetFileName(d).StartsWith($"{major}.", StringComparison.Ordinal))
            ?? Directory.GetDirectories(packRoot).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

        if (version is null)
        {
            warnings.Add($"{packName} has no installed version");
            return;
        }

        var refRoot = Path.Combine(version, "ref", targetFramework);
        if (!Directory.Exists(refRoot))
        {
            var fallback = Directory.GetDirectories(Path.Combine(version, "ref")).FirstOrDefault();
            if (fallback is null)
            {
                warnings.Add($"{packName} has no ref folder for {targetFramework}");
                return;
            }
            refRoot = fallback;
        }

        paths.AddRange(Directory.GetFiles(refRoot, "*.dll", SearchOption.TopDirectoryOnly));
    }

    private void AddProjectAssets(List<string> paths, ProjectLoadInfo project, string targetFramework, List<string> warnings)
    {
        if (!File.Exists(project.ProjectAssetsPath))
        {
            if (project.PackageReferences.Count > 0)
                warnings.Add(AnalysisErrorCodes.ProjectNotRestored + $": {project.ProjectAssetsPath} is missing; NuGet symbols may be unresolved");
            return;
        }

        try
        {
            using var stream = File.OpenRead(project.ProjectAssetsPath);
            using var json = JsonDocument.Parse(stream);
            var root = json.RootElement;
            if (!root.TryGetProperty("targets", out var targets) || targets.ValueKind != JsonValueKind.Object)
                return;

            var target = targets.EnumerateObject()
                .FirstOrDefault(t => t.Name.Equals(targetFramework, StringComparison.OrdinalIgnoreCase)
                                     || t.Name.StartsWith(targetFramework + "/", StringComparison.OrdinalIgnoreCase));
            if (target.Value.ValueKind != JsonValueKind.Object)
                return;

            var packageFolders = new List<string>();
            if (root.TryGetProperty("packageFolders", out var folders) && folders.ValueKind == JsonValueKind.Object)
                packageFolders.AddRange(folders.EnumerateObject().Select(f => f.Name));

            foreach (var library in target.Value.EnumerateObject())
            {
                if (library.Value.ValueKind != JsonValueKind.Object
                    || !library.Value.TryGetProperty("compile", out var compile)
                    || compile.ValueKind != JsonValueKind.Object)
                    continue;

                var parts = library.Name.Split('/', 2);
                if (parts.Length != 2)
                    continue;
                foreach (var asset in compile.EnumerateObject())
                {
                    if (asset.Name.EndsWith("_._", StringComparison.Ordinal))
                        continue;
                    foreach (var folder in packageFolders)
                    {
                        var candidate = Path.Combine(folder, parts[0], parts[1], asset.Name.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(candidate))
                        {
                            paths.Add(candidate);
                            break;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"could not read project.assets.json for {project.Name}: {ex.Message}");
        }
    }

    private void AddPackageFallbacks(List<string> paths, ProjectLoadInfo project, string targetFramework, List<string> warnings)
    {
        foreach (var package in project.PackageReferences)
        {
            if (string.IsNullOrWhiteSpace(package.Version))
            {
                warnings.Add($"package '{package.Id}' has no resolved version; restore is required for its symbols");
                continue;
            }

            var packageDir = Path.Combine(_nugetRoot, package.Id.ToLowerInvariant(), package.Version);
            if (!Directory.Exists(packageDir))
                continue;

            foreach (var area in new[] { "ref", "lib" })
            {
                var dir = Path.Combine(packageDir, area, targetFramework);
                if (Directory.Exists(dir))
                    paths.AddRange(Directory.GetFiles(dir, "*.dll", SearchOption.TopDirectoryOnly));
            }
        }
    }

    private static IReadOnlyList<MetadataReference> BuildManagedReferences(List<string> paths, List<string> warnings)
    {
        var candidates = paths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(File.Exists)
            .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
            .Where(IsManaged)
            .Select(p => (Path: p, Name: Path.GetFileNameWithoutExtension(p), Version: ReadVersion(p)))
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(c => c.Version ?? new Version(0, 0)).First())
            .ToList();

        var references = new List<MetadataReference>();
        foreach (var candidate in candidates)
        {
            try
            {
                references.Add(MetadataReference.CreateFromFile(candidate.Path));
            }
            catch (Exception ex)
            {
                warnings.Add($"reference '{candidate.Path}' could not be loaded: {ex.Message}");
            }
        }
        return references;
    }

    private static Version? ReadVersion(string path)
    {
        if (VersionCache.TryGetValue(path, out var known))
            return known;
        try
        {
            var version = System.Reflection.AssemblyName.GetAssemblyName(path).Version;
            VersionCache[path] = version;
            return version;
        }
        catch
        {
            VersionCache[path] = null;
            return null;
        }
    }

    private static bool IsManaged(string path)
    {
        if (ManagedCache.TryGetValue(path, out var known))
            return known;
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            var managed = reader.HasMetadata;
            ManagedCache[path] = managed;
            return managed;
        }
        catch
        {
            ManagedCache[path] = false;
            return false;
        }
    }

    private static bool RequiresAspNetCore(ProjectLoadInfo project) =>
        (project.Sdk?.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase) ?? false)
        || project.FrameworkReferences.Any(r => r.Equals("Microsoft.AspNetCore.App", StringComparison.OrdinalIgnoreCase));

    private static bool RequiresWindowsDesktop(ProjectLoadInfo project) =>
        (project.TargetFramework?.Contains("-windows", StringComparison.OrdinalIgnoreCase) ?? false)
        || project.FrameworkReferences.Any(r => r.Equals("Microsoft.WindowsDesktop.App", StringComparison.OrdinalIgnoreCase));

    private static string NormalizeTargetFramework(string? targetFramework)
    {
        if (string.IsNullOrWhiteSpace(targetFramework))
            return "net10.0";
        var value = targetFramework.Trim();
        var dash = value.IndexOf('-');
        return dash > 0 ? value[..dash] : value;
    }

    private static int? ParseMajor(string targetFramework)
    {
        var value = targetFramework.TrimStart('n', 'e', 't');
        var dot = value.IndexOf('.');
        return int.TryParse(dot >= 0 ? value[..dot] : value, out var major) ? major : null;
    }

    private static Version? ParseVersion(string value) =>
        Version.TryParse(value.Split('-')[0], out var version) ? version : null;
}
