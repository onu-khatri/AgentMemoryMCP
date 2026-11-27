using System.Diagnostics;
using System.Globalization;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.Infrastructure.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysisHost;

/// <summary>
/// Runs the warm-up in a short-lived child process. The child builds and persists fragments, then
/// exits, so all compilation and metadata memory is reclaimed by the OS while the stdio host stays
/// at its idle footprint.
/// </summary>
public sealed class ProcessWarmupExecutor(
    IOptions<TargetAppOptions> targetOptions,
    IOptions<RepositoryOptions> repositoryOptions,
    IOptions<SourceCodeAnalysisOptions> analysisOptions,
    SnapshotFragmentStore fragments,
    TimeProvider timeProvider,
    ILogger<ProcessWarmupExecutor> logger) : IWarmupExecutor
{
    public async Task<DateTimeOffset> ExecuteAsync(
        string snapshotId,
        DateTimeOffset startedAt,
        string reason,
        CancellationToken cancellationToken)
    {
        var settings = analysisOptions.Value;
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            throw new InvalidOperationException("the current process path is unavailable; cannot start the warm-up process");

        var arguments = new List<string>();
        if (Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var entry = System.Reflection.Assembly.GetEntryAssembly()?.Location;
            if (string.IsNullOrWhiteSpace(entry) || !File.Exists(entry))
                entry = Environment.GetCommandLineArgs().FirstOrDefault();
            if (string.IsNullOrWhiteSpace(entry) || !File.Exists(entry))
                throw new InvalidOperationException("cannot locate the SCA host assembly to start the warm-up process");
            arguments.Add(entry);
        }

        arguments.Add("--warmup-only");
        arguments.Add($"--snapshot-id={snapshotId}");
        arguments.Add($"--warmup-started-at={startedAt:O}");

        var startInfo = new ProcessStartInfo
        {
            FileName = processPath,
            WorkingDirectory = Directory.GetCurrentDirectory(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        var solutionRoot = targetOptions.Value.SolutionRoot;
        if (!string.IsNullOrWhiteSpace(solutionRoot))
            startInfo.Environment["TargetApp__SolutionRoot"] = solutionRoot;

        var repositoryId = repositoryOptions.Value.Id;
        if (!string.IsNullOrWhiteSpace(repositoryId))
            startInfo.Environment["Repository__Id"] = repositoryId;

        startInfo.Environment["SourceCodeAnalysis__EnableSnapshotFragments"] =
            settings.EnableSnapshotFragments.ToString(CultureInfo.InvariantCulture);
        startInfo.Environment["SourceCodeAnalysis__SnapshotFragmentRetention"] =
            settings.SnapshotFragmentRetention.ToString(CultureInfo.InvariantCulture);
        startInfo.Environment["SourceCodeAnalysis__MaxWarmupDurationMinutes"] =
            settings.MaxWarmupDurationMinutes.ToString(CultureInfo.InvariantCulture);
        startInfo.Environment["SourceCodeAnalysis__WarmupRetryAfterSeconds"] =
            settings.WarmupRetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("the warm-up process could not be started");

        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        var onExit = new EventHandler((_, _) => TryKill(process));
        AppDomain.CurrentDomain.ProcessExit += onExit;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(settings.MaxWarmupDurationMinutes, 1, 240)));

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw new TimeoutException($"the warm-up process did not finish within {settings.MaxWarmupDurationMinutes} minute(s)");
            }

            var output = await stdout.ConfigureAwait(false);
            var error = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                logger.LogWarning(
                    "source-code-analysis warm-up process exited with code {ExitCode}; stderr: {Error}",
                    process.ExitCode,
                    error);
                throw new InvalidOperationException($"the warm-up process failed with exit code {process.ExitCode}");
            }

            if (!string.IsNullOrWhiteSpace(output))
                logger.LogDebug("source-code-analysis warm-up process output: {Output}", output);

            var manifest = fragments.TryReadManifest();
            return manifest?.WarmupCompletedAtUtc ?? timeProvider.GetUtcNow();
        }
        finally
        {
            AppDomain.CurrentDomain.ProcessExit -= onExit;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
        }
    }
}
