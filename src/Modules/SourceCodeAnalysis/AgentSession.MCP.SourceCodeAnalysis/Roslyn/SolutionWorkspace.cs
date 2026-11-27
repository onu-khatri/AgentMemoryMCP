using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Cached <see cref="AdhocWorkspace"/> over the consumer's source files, with per-project
/// framework/package references and synthetic SDK global usings. Source files are loaded lazily.
/// </summary>
public sealed class SolutionWorkspace(
    IOptions<TargetAppOptions> options,
    IOptions<SourceCodeAnalysisOptions>? analysisOptions = null,
    AnalysisMemoryRegistry? memoryRegistry = null,
    TimeProvider? timeProvider = null)
{
    private readonly TargetAppOptions _options = options.Value;
    private readonly SourceCodeAnalysisOptions? _analysisSettings = analysisOptions?.Value;
    private readonly AnalysisMemoryRegistry? _memoryRegistry = memoryRegistry;
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly int _workspaceLockTimeoutSeconds = Math.Clamp(
        analysisOptions?.Value.WorkspaceLockTimeoutSeconds ?? 5, 1, 60);
    private readonly int _warmupRetryAfterSeconds = Math.Clamp(
        analysisOptions?.Value.WarmupRetryAfterSeconds ?? 30, 5, 600);
    private readonly SolutionIndexStore _index = new(options.Value.SolutionRoot);
    private readonly ReferenceAssemblyResolver _referenceResolver = new();
    private readonly object _gate = new();
    private readonly SemaphoreSlim _compilationGate = new(
        Math.Clamp(Environment.ProcessorCount / 2, 1, 2));
    private readonly ConcurrentDictionary<ProjectId, Lazy<Task<Compilation?>>> _compilations = new();
    private readonly List<string> _warnings = [];

    private Solution? _solution;
    private AdhocWorkspace? _adhocWorkspace;
    private string? _fingerprint;
    private string? _cachedFingerprint;
    private DateTimeOffset _cachedFingerprintAt;
    private IReadOnlyList<ProjectDiscoveryInfo>? _projectInfos;
    private List<string>? _sourceFiles;
    private bool _registered;

    public bool IsSnapshotLoaded => _solution is not null;

    public DateTimeOffset LastAccessedUtc { get; private set; } = DateTimeOffset.UtcNow;

    public long EstimatedBytes { get; private set; }


    /// <summary>Project metadata discovered from <c>.csproj</c> files (or the fallback project).</summary>
    public sealed record ProjectDiscoveryInfo(ProjectInfo Info, ProjectLoadInfo Load)
    {
        public string? TargetFramework => Load.TargetFramework;

        public IReadOnlyList<string> ProjectReferencePaths =>
            Load.ProjectReferences.Select(r => r.Path).ToList();
    }

    public IReadOnlyList<string> Warnings
    {
        get
        {
            lock (_warnings)
                return _warnings.ToList();
        }
    }

    public Task<Solution> GetSolutionAsync(CancellationToken ct)
    {
        EnsureRegistered();
        if (!Monitor.TryEnter(_gate, TimeSpan.FromSeconds(_workspaceLockTimeoutSeconds)))
            throw new AnalysisWarmupException("workspace", _warmupRetryAfterSeconds);
        try
        {
            var fingerprint = GetSnapshotId();
            if (_solution is not null && fingerprint == _fingerprint)
            {
                Touch();
                return Task.FromResult(_solution);
            }

            lock (_warnings)
                _warnings.Clear();
            _compilations.Clear();
            RestoreFromIndex(fingerprint);
            var before = GC.GetTotalMemory(forceFullCollection: false);
            _solution = BuildSolution();
            EstimatedBytes = Math.Max(0, GC.GetTotalMemory(forceFullCollection: false) - before);
            _fingerprint = fingerprint;
            _index.Save(BuildIndexRecord(fingerprint));
            Touch();
            return Task.FromResult(_solution);
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public async Task PreloadAsync(CancellationToken ct) => await GetSolutionAsync(ct).ConfigureAwait(false);

    public string GetSnapshotId()
    {
        EnsureRegistered();
        var now = _time.GetUtcNow();
        var ttl = TimeSpan.FromSeconds(Math.Clamp(_analysisSettings?.FingerprintCacheSeconds ?? 5, 0, 300));
        if (ttl > TimeSpan.Zero && _cachedFingerprint is not null && now - _cachedFingerprintAt < ttl)
            return _cachedFingerprint;

        _cachedFingerprint = ComputeFingerprint();
        _cachedFingerprintAt = now;
        return _cachedFingerprint;
    }

    public void ReleaseSnapshot()
    {
        lock (_gate)
        {
            _compilations.Clear();
            _solution = null;
            _fingerprint = null;
            _referenceResolver.ReleaseCache();
            _adhocWorkspace?.Dispose();
            _adhocWorkspace = null;
            EstimatedBytes = 0;
        }
    }

    private void EnsureRegistered()
    {
        if (_registered || _memoryRegistry is null)
            return;
        _registered = true;
        _memoryRegistry.Register(
            "workspace",
            () => IsSnapshotLoaded,
            () => EstimatedBytes,
            ReleaseSnapshot);
    }

    private void Touch()
    {
        LastAccessedUtc = _time.GetUtcNow();
        _memoryRegistry?.Touch("workspace");
    }


    public IReadOnlyList<ProjectDiscoveryInfo> GetProjectInfos()
    {
        if (_projectInfos is not null)
            return _projectInfos;

        var projects = DiscoverProjects();
        _projectInfos = projects.Count > 0 ? projects : [CreateFallbackProjectInfo()];
        return _projectInfos;
    }

    public IEnumerable<string> EnumerateSourceFiles()
    {
        if (_sourceFiles is not null)
            return _sourceFiles;

        _sourceFiles = EnumerateSourceFilesRaw();
        return _sourceFiles;
    }

    public async Task<Compilation?> GetCompilationAsync(Project project, CancellationToken ct)
    {
        var lazy = _compilations.GetOrAdd(project.Id,
            _ => new Lazy<Task<Compilation?>>(() => CompileAsync(project), LazyThreadSafetyMode.ExecutionAndPublication));
        var task = lazy.Value;
        return await task.WaitAsync(ct).ConfigureAwait(false);
    }

    private async Task<Compilation?> CompileAsync(Project project)
    {
        await _compilationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await project.GetCompilationAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _compilationGate.Release();
        }
    }

    public string? GetProjectNameForFile(string file)
    {
        var infos = GetProjectInfos();
        var full = Path.GetFullPath(file);
        var match = infos
            .Where(i => !string.IsNullOrWhiteSpace(i.Load.ProjectDirectory))
            .OrderByDescending(i => i.Load.ProjectDirectory.Length)
            .FirstOrDefault(i => full.StartsWith(
                i.Load.ProjectDirectory + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));

        return match?.Info.Name ?? infos.FirstOrDefault()?.Info.Name;
    }

    private void RestoreFromIndex(string fingerprint)
    {
        var record = _index.TryLoad(fingerprint);
        if (record is null || record.Projects.Any(p => p.Load is null))
            return;

        try
        {
            _projectInfos = record.Projects.Select(p => CreateDiscoveryInfo(p.Load!)).ToList();
            _sourceFiles = record.SourceFiles.ToList();
        }
        catch
        {
            _projectInfos = null;
            _sourceFiles = null;
        }
    }

    private SolutionIndexStore.IndexRecord BuildIndexRecord(string fingerprint) => new(
        fingerprint,
        GetProjectInfos().Select(p => new SolutionIndexStore.ProjectRecord(
            p.Info.Name,
            p.Info.AssemblyName ?? p.Info.Name,
            p.Info.CompilationOptions?.OutputKind == OutputKind.ConsoleApplication ? "Exe" : "Library",
            p.TargetFramework,
            p.Info.FilePath,
            p.ProjectReferencePaths.ToArray(),
            p.Load)).ToList(),
        EnumerateSourceFilesRaw(),
        SolutionIndexStore.CurrentSchemaVersion);

    private Solution BuildSolution()
    {
        var workspace = new AdhocWorkspace();
        _adhocWorkspace = workspace;
        var projects = GetProjectInfos();
        var idByPath = new Dictionary<string, ProjectId>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in projects)
            idByPath[info.Load.ProjectPath] = ProjectId.CreateNewId();

        var loadByPath = projects.ToDictionary(p => p.Load.ProjectPath, p => p.Load, StringComparer.OrdinalIgnoreCase);
        var projectById = new Dictionary<ProjectId, Project>();
        foreach (var info in projects)
        {
            var id = idByPath[info.Load.ProjectPath];
            var projectInfo = info.Info.WithId(id);

            var projectReferences = TransitiveProjectReferences(info.Load.ProjectPath, loadByPath, idByPath)
                .Select(path => new ProjectReference(idByPath[path]))
                .ToList();
            if (projectReferences.Count > 0)
                projectInfo = projectInfo.WithProjectReferences(projectReferences);

            var resolution = _referenceResolver.Resolve(info.Load);
            projectInfo = projectInfo.WithMetadataReferences(resolution.References);
            foreach (var warning in resolution.Warnings)
                AddWarning($"{info.Info.Name}: {warning}");

            var project = workspace.AddProject(projectInfo);
            projectById[project.Id] = project;

            var globalUsings = GlobalUsingsProvider.BuildSource(info.Load);
            if (!string.IsNullOrWhiteSpace(globalUsings))
            {
                var syntheticPath = Path.Combine(info.Load.ProjectDirectory, "__sca_global_usings.g.cs");
                var text = SourceText.From(globalUsings, Encoding.UTF8);
                var documentInfo = DocumentInfo.Create(
                    DocumentId.CreateNewId(project.Id),
                    "__sca_global_usings.g.cs",
                    filePath: syntheticPath,
                    loader: TextLoader.From(TextAndVersion.Create(text, VersionStamp.Create(), syntheticPath)));
                workspace.AddDocument(documentInfo);
            }
        }

        if (projectById.Count == 0)
            return workspace.CurrentSolution;

        var fallback = projectById.Values.First();
        foreach (var file in EnumerateSourceFiles())
        {
            var name = Path.GetRelativePath(_options.SolutionRoot, file).Replace('\\', '/');
            var owner = FindOwningProject(projectById, file) ?? fallback;
            var documentInfo = DocumentInfo.Create(
                DocumentId.CreateNewId(owner.Id),
                name,
                filePath: file,
                loader: new FileTextLoader(file));
            workspace.AddDocument(documentInfo);
        }

        return workspace.CurrentSolution;
    }

    private static IEnumerable<string> TransitiveProjectReferences(
        string projectPath,
        IReadOnlyDictionary<string, ProjectLoadInfo> loadByPath,
        IReadOnlyDictionary<string, ProjectId> idByPath)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        queue.Enqueue(projectPath);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!loadByPath.TryGetValue(current, out var load))
                continue;
            foreach (var reference in load.ProjectReferences)
            {
                if (!idByPath.ContainsKey(reference.Path) || !result.Add(reference.Path))
                    continue;
                queue.Enqueue(reference.Path);
            }
        }
        return result;
    }

    private static Project? FindOwningProject(Dictionary<ProjectId, Project> projects, string file)
    {
        var full = Path.GetFullPath(file);
        return projects.Values
            .Where(p => p.FilePath is not null)
            .OrderByDescending(p => p.FilePath!.Length)
            .FirstOrDefault(p => full.StartsWith(
                Path.GetDirectoryName(p.FilePath!) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
    }

    private List<ProjectDiscoveryInfo> DiscoverProjects()
    {
        if (!Directory.Exists(_options.SolutionRoot))
            return [];

        var centralVersions = ProjectLoadInfo.LoadCentralPackageVersions(_options.SolutionRoot);
        var result = new List<ProjectDiscoveryInfo>();
        foreach (var csproj in Directory.EnumerateFiles(_options.SolutionRoot, "*.csproj", SearchOption.AllDirectories))
        {
            if (IsExcluded(csproj))
                continue;
            var load = ProjectLoadInfo.Load(csproj, centralVersions);
            result.Add(CreateDiscoveryInfo(load));
        }

        return result;
    }

    private static ProjectDiscoveryInfo CreateDiscoveryInfo(ProjectLoadInfo load)
    {
        var outputKind = load.OutputType.Equals("Exe", StringComparison.OrdinalIgnoreCase)
            ? OutputKind.ConsoleApplication
            : OutputKind.DynamicallyLinkedLibrary;
        var parseOptions = new CSharpParseOptions(
            languageVersion: LanguageVersion.Latest,
            documentationMode: DocumentationMode.Parse,
            preprocessorSymbols: load.DefineConstants);
        var projectInfo = ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Create(),
            load.Name,
            load.AssemblyName,
            LanguageNames.CSharp,
            filePath: load.ProjectPath,
            outputFilePath: null,
            compilationOptions: new CSharpCompilationOptions(outputKind),
            parseOptions: parseOptions,
            metadataReferences: []);
        return new ProjectDiscoveryInfo(projectInfo, load);
    }

    private static ProjectDiscoveryInfo CreateFallbackProjectInfo()
    {
        var root = Directory.GetCurrentDirectory();
        var load = ProjectLoadInfo.Load(Path.Combine(root, "Consumer.csproj")) with
        {
            Name = "Consumer",
            AssemblyName = "Consumer",
            TargetFramework = "net10.0",
            TargetFrameworks = ["net10.0"],
            ImplicitUsings = true,
            Warnings = []
        };
        return CreateDiscoveryInfo(load);
    }

    private List<string> EnumerateSourceFilesRaw()
    {
        if (!Directory.Exists(_options.SolutionRoot))
            return [];

        return Directory.EnumerateFiles(_options.SolutionRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsExcluded(f))
            .ToList();
    }

    private IEnumerable<string> EnumerateFingerprintFiles()
    {
        if (!Directory.Exists(_options.SolutionRoot))
            yield break;

        foreach (var file in EnumerateSourceFilesRaw())
            yield return file;

        foreach (var name in new[] { "*.csproj", "Directory.Build.props", "Directory.Packages.props", "global.json" })
        {
            if (name.Contains('*'))
            {
                foreach (var file in Directory.EnumerateFiles(_options.SolutionRoot, name, SearchOption.AllDirectories))
                    if (!IsExcluded(file))
                        yield return file;
            }
            else
            {
                var file = Path.Combine(_options.SolutionRoot, name);
                if (File.Exists(file))
                    yield return file;
            }
        }

        foreach (var file in Directory.EnumerateFiles(_options.SolutionRoot, "project.assets.json", SearchOption.AllDirectories))
        {
            var rel = file.Replace('\\', '/');
            if (!rel.Contains("/.tmp/", StringComparison.OrdinalIgnoreCase)
                && !rel.Contains("/.worktrees/", StringComparison.OrdinalIgnoreCase)
                && !rel.Contains("/publish/", StringComparison.OrdinalIgnoreCase))
            {
                yield return file;
            }
        }
    }

    private static bool IsExcluded(string path)
    {
        var rel = path.Replace('\\', '/');
        return rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/TestResults/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/.git/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/node_modules/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/.vs/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/.backup/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/.worktrees/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/publish/", StringComparison.OrdinalIgnoreCase)
            || rel.Contains("/.tmp/", StringComparison.OrdinalIgnoreCase);
    }

    private void AddWarning(string warning)
    {
        lock (_warnings)
        {
            if (!_warnings.Contains(warning, StringComparer.Ordinal))
                _warnings.Add(warning);
        }
    }

    private string ComputeFingerprint()
    {
        var sb = new StringBuilder();
        foreach (var file in EnumerateFingerprintFiles().OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file);
            if (!info.Exists)
                continue;
            sb.Append(file).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('\n');
        }

        return "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
    }
}
