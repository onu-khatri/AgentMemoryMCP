using System.Diagnostics;
using System.Text.Json;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

var root = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Directory.GetCurrentDirectory();
if (!Directory.Exists(root))
{
    Console.Error.WriteLine($"Solution root not found: {root}");
    return 2;
}

var targetOptions = Options.Create(new TargetAppOptions { SolutionRoot = root });
var codeSearchOptions = Options.Create(new CodeSearchOptions());
var timings = new Dictionary<string, double>();

// Cold workspace build — the cold-start proxy: project discovery + document map + (once) metadata references.
var coldWorkspace = new SolutionWorkspace(targetOptions);
var coldSolution = Time(
    () => coldWorkspace.GetSolutionAsync(CancellationToken.None).GetAwaiter().GetResult(),
    "workspace_cold_ms", timings);

// Warm — cached instance (Assert.Same contract).
Time(
    () => coldWorkspace.GetSolutionAsync(CancellationToken.None).GetAwaiter().GetResult(),
    "workspace_warm_ms", timings);

var sourceFiles = coldWorkspace.EnumerateSourceFiles().Count();
var projectNames = coldSolution.Projects.Select(p => p.Name).ToList();

// Overview — discovery-only, never parses source.
var overview = new SolutionOverviewService(targetOptions, coldWorkspace);
Time(
    () => overview.GetOverviewAsync(null, CancellationToken.None).GetAwaiter().GetResult(),
    "overview_first_ms", timings);

// Tier 0 text search — streams files directly, no Roslyn solution/compilation.
var reader = new SourceCodeReaderService(targetOptions, coldWorkspace);
const string query = "OrderService";
var hits = Time(
    () => reader.SearchCodeTextAsync(query, null, null, 200, CancellationToken.None).GetAwaiter().GetResult(),
    "text_search_ms", timings);

// Naive string scan baseline (illustrative lower bound for ripgrep, which is SIMD-optimized).
var baselineHits = Time(
    () => NaiveScan(coldWorkspace, query, 200),
    "baseline_scan_ms", timings);

// Semantic cold — fresh workspace, first Compilation (shared metadata built once + parse).
var semanticWorkspace = new SolutionWorkspace(targetOptions);
var semanticReader = new SourceCodeReaderService(targetOptions, semanticWorkspace);
var semanticTests = new TestDiscoveryService(semanticWorkspace);
var codeSearch = new CodeSearchService(codeSearchOptions, semanticWorkspace, semanticReader, semanticTests);
var symbols = Time(
    () => codeSearch.SearchSymbolsAsync("Repository", null, 50, CancellationToken.None).GetAwaiter().GetResult(),
    "code_search_cold_ms", timings);

var textSearchRatio = timings["text_search_ms"] / Math.Max(0.1, timings["baseline_scan_ms"]);
var report = new
{
    generatedAtUtc = DateTimeOffset.UtcNow,
    solutionRoot = root,
    projectCount = projectNames.Count,
    sourceFiles,
    projectNames,
    measurements = timings,
    textSearchHits = hits.Count,
    baselineScanHits = baselineHits,
    codeSearchSymbols = symbols.Count,
    provisionalThresholds = new
    {
        overviewFirstUnder50ms = new { threshold = 50.0, value = timings["overview_first_ms"], passed = timings["overview_first_ms"] <= 50.0 },
        textSearchWithin2xNaiveScan = new { threshold = 2.0, ratio = textSearchRatio, passed = textSearchRatio <= 2.0 },
        warmWorkspaceCheaperThanCold = new { threshold = 0.25, ratio = timings["workspace_warm_ms"] / Math.Max(0.1, timings["workspace_cold_ms"]), passed = timings["workspace_warm_ms"] / Math.Max(0.1, timings["workspace_cold_ms"]) < 0.25 },
    },
    note = "Cold start of the OS process is not measurable in-process; workspace_cold_ms and code_search_cold_ms proxy the dominant cold-start cost. baseline_scan_ms is a naive string scan, not ripgrep (SIMD-optimized)."
};

Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
return 0;

static T Time<T>(Func<T> action, string name, IDictionary<string, double> timings)
{
    var stopwatch = Stopwatch.StartNew();
    var result = action();
    stopwatch.Stop();
    timings[name] = stopwatch.Elapsed.TotalMilliseconds;
    return result;
}

static int NaiveScan(SolutionWorkspace workspace, string query, int limit)
{
    var count = 0;
    foreach (var file in workspace.EnumerateSourceFiles())
    {
        string content;
        try { content = File.ReadAllText(file); }
        catch { continue; }

        var idx = 0;
        while ((idx = content.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            if (++count >= limit)
                return count;
            idx += Math.Max(1, query.Length);
        }
    }
    return count;
}