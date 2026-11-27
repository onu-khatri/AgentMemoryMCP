using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.Extensions.Options;
using System.Diagnostics;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Reads local Git diffs (read-only) against an optional base revision. Never fetches
/// remotes or modifies Git state.
/// </summary>
public sealed class GitDiffService(IOptions<TargetAppOptions> options)
{
    private readonly TargetAppOptions _options = options.Value;

    public string? RepositoryRoot { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>A changed file with its changed line numbers (1-based).</summary>
    public sealed record ChangedFile(string Path, IReadOnlyList<int> ChangedLines);

    /// <summary>
    /// Returns changed files + changed line numbers for the working tree vs <paramref name="baseRevision"/>
    /// (defaults to HEAD), including untracked files. Returns an empty list with LastError when Git is
    /// unavailable or the revision is invalid.
    /// </summary>
    public async Task<IReadOnlyList<ChangedFile>> GetChangedFilesAsync(string? baseRevision, CancellationToken ct)
    {
        RepositoryRoot = null;
        LastError = null;
        var start = _options.SolutionRoot;
        if (!Directory.Exists(start))
        {
            LastError = AnalysisErrorCodes.InvalidPath;
            return [];
        }

        var root = (await RunGitAsync(start, "rev-parse", "--show-toplevel", ct))?.Trim();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            LastError = AnalysisErrorCodes.NotGitRepository;
            return [];
        }
        RepositoryRoot = Path.GetFullPath(root);

        var baseRef = string.IsNullOrWhiteSpace(baseRevision) ? "HEAD" : baseRevision.Trim();
        if (await RunGitAsync(RepositoryRoot, "rev-parse", $"--verify {baseRef}^{{commit}}", ct) is null)
        {
            LastError = AnalysisErrorCodes.InvalidRevision;
            return [];
        }

        var diff = await RunGitAsync(RepositoryRoot, "diff", $"--unified=0 {baseRef} --", ct);
        if (diff is null)
        {
            LastError = AnalysisErrorCodes.GitUnavailable;
            return [];
        }

        var files = ParseDiff(diff).ToList();
        var untracked = await RunGitAsync(RepositoryRoot, "ls-files", "--others --exclude-standard", ct);
        if (!string.IsNullOrWhiteSpace(untracked))
        {
            foreach (var line in untracked.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var full = Path.Combine(RepositoryRoot, line.Replace('/', Path.DirectorySeparatorChar));
                var count = File.Exists(full) ? Math.Max(1, File.ReadLines(full).Count()) : 1;
                files.Add(new ChangedFile(line, Enumerable.Range(1, count).ToList()));
            }
        }

        return files
            .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ChangedFile(g.Key, g.SelectMany(f => f.ChangedLines).Distinct().OrderBy(l => l).ToList()))
            .ToList();
    }

    private static async Task<string?> RunGitAsync(
        string workingDirectory, string command, string arguments, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = $"{command} {arguments}",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";

            using var process = Process.Start(psi);
            if (process is null)
                return null;

            // Read stdout/stderr concurrently to avoid pipe-buffer deadlock.
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            _ = process.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return null;
            }
            var stdout = await stdoutTask.ConfigureAwait(false);
            return process.ExitCode == 0 ? stdout : null;
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<ChangedFile> ParseDiff(string diff)
    {
        var result = new List<ChangedFile>();
        string? currentFile = null;
        var currentLines = new List<int>();

        void Flush()
        {
            if (currentFile is not null)
            {
                result.Add(new ChangedFile(currentFile, currentLines.Distinct().OrderBy(x => x).ToList()));
                currentFile = null;
                currentLines = [];
            }
        }

        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith("+++ b/", StringComparison.Ordinal))
            {
                Flush();
                currentFile = line["+++ b/".Length..].Trim();
            }
            else if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                // Parse the hunk header: @@ -oldStart,oldCount +newStart,newCount @@
                var plusIdx = line.IndexOf('+');
                if (plusIdx >= 0)
                {
                    var newPart = line[(plusIdx + 1)..];
                    var commaIdx = newPart.IndexOf(',');
                    var startStr = commaIdx >= 0 ? newPart[..commaIdx] : newPart.Split(' ')[0];
                    if (int.TryParse(startStr.Trim(), out var start))
                    {
                        var count = 1;
                        if (commaIdx >= 0)
                        {
                            var countStr = newPart[(commaIdx + 1)..].Split(' ')[0];
                            int.TryParse(countStr.Trim(), out count);
                        }
                        for (var i = 0; i < count; i++)
                            currentLines.Add(start + i);
                    }
                }
            }
        }

        Flush();
        return result;
    }
}