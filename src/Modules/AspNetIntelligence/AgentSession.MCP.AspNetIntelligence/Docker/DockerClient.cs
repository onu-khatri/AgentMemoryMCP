using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AgentSession.MCP.AspNetIntelligence.Docker;

/// <summary>
/// Read-only Docker facade. Invokes a fixed set of <c>docker compose</c> subcommands
/// (never exec/run/up/down/prune) against the consumer's compose project and returns
/// sanitized, byte-capped results. Parameters are validated/clamped.
/// </summary>
public sealed partial class DockerClient(IOptions<DockerOptions> options, IOptions<TargetAppOptions> targetOptions)
{
    private readonly DockerOptions _options = options.Value;
    private readonly TargetAppOptions _targetOptions = targetOptions.Value;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex ServiceNameRegex();

    [GeneratedRegex(@"(?i)(password\s*=\s*)[^;""\s]+|(access[_\-]?token[""']?\s*[:=]\s*[""']?)[^""'\s,;]+")]
    private static partial Regex SecretPattern();

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

    public async Task<IReadOnlyList<DockerContainerDto>> ListContainersAsync(CancellationToken ct)
    {
        var output = await RunAsync("ps --format {{.Service}}\t{{.Name}}\t{{.State}}", ct);

        var containers = new List<DockerContainerDto>();
        foreach (var line in output)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var parts = line.Split('\t', 3);
            if (parts.Length < 3)
                continue;

            containers.Add(new DockerContainerDto(
                Service: parts[0].Trim(),
                ContainerName: parts[1].Trim(),
                State: parts[2].Trim()));
        }

        return containers;
    }

    public async Task<DockerLogsResultDto> GetLogsAsync(
        string service, int tail, string? pattern, int context, string? since, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service) || !ServiceNameRegex().IsMatch(service))
            throw new ArgumentException("service must be a valid compose service name.", nameof(service));

        var tailClamped = Math.Clamp(tail <= 0 ? _options.LogTailDefault : tail, 1, _options.LogTailMax);
        var contextClamped = Math.Clamp(context, 0, _options.ContextMax);

        var args = $"logs --no-color --tail {tailClamped}";
        if (!string.IsNullOrWhiteSpace(since))
            args += $" --since {since}";
        args += $" {service}";

        var raw = await RunAsync(args, ct);

        IReadOnlyList<string> lines;
        int matched;
        if (string.IsNullOrWhiteSpace(pattern))
        {
            lines = raw;
            matched = raw.Count;
        }
        else
        {
            var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
            (lines, matched) = FilterWithContext(raw, regex, contextClamped);
        }

        var capped = CapToBytes(lines, _options.ResponseMaxBytes, out var truncated);
        var redacted = capped.Select(Redact).ToList();

        return new DockerLogsResultDto(redacted, matched, truncated);
    }

    private static (IReadOnlyList<string> Lines, int Matched) FilterWithContext(
        IReadOnlyList<string> raw, Regex regex, int context)
    {
        var matchIndexes = new List<int>();
        for (var i = 0; i < raw.Count; i++)
        {
            if (regex.IsMatch(raw[i]))
                matchIndexes.Add(i);
        }

        if (matchIndexes.Count == 0)
            return ([], 0);

        var include = new SortedSet<int>();
        foreach (var matchIndex in matchIndexes)
        {
            var start = Math.Max(0, matchIndex - context);
            var end = Math.Min(raw.Count - 1, matchIndex + context);
            for (var i = start; i <= end; i++)
                include.Add(i);
        }

        return (include.Select(i => raw[i]).ToList(), matchIndexes.Count);
    }

    private static IReadOnlyList<string> CapToBytes(IReadOnlyList<string> lines, int maxBytes, out bool truncated)
    {
        var result = new List<string>();
        var total = 0;
        truncated = false;
        var max = Math.Max(1024, maxBytes);

        foreach (var line in lines)
        {
            var size = Encoding.UTF8.GetByteCount(line) + 1;
            if (total + size > max)
            {
                truncated = true;
                break;
            }

            result.Add(line);
            total += size;
        }

        return result;
    }

    private static string Redact(string line) => SecretPattern().Replace(line, "$1$2***");

    private string ResolveComposeProjectPath()
    {
        var value = _options.ComposeProjectPath;
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        if (Path.IsPathRooted(value))
            return value;

        var root = _targetOptions.SolutionRoot;
        return string.IsNullOrWhiteSpace(root) ? value : Path.Combine(root, value);
    }

    private async Task<IReadOnlyList<string>> RunAsync(string args, CancellationToken ct)
    {
        var composePath = ResolveComposeProjectPath();
        if (string.IsNullOrWhiteSpace(composePath))
            throw new InvalidOperationException("Docker:ComposeProjectPath is not configured.");

        var startInfo = new ProcessStartInfo
        {
            FileName = "docker",
            Arguments = $"compose {args}",
            WorkingDirectory = composePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Failed to start the docker CLI.");

            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            var timeout = TimeSpan.FromSeconds(Math.Clamp(_options.ProcessTimeoutSeconds, 5, 300));
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                TryKill(process);
                throw new TimeoutException($"docker compose timed out after {timeout.TotalSeconds:0}s.");
            }

            var stderr = await stderrTask;
            if (process.ExitCode != 0 && !string.IsNullOrWhiteSpace(stderr))
                throw new InvalidOperationException(stderr.Trim());

            var stdout = await stdoutTask;
            return stdout.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        }
        catch (Exception ex) when (ex is not InvalidOperationException and not TimeoutException)
        {
            throw new InvalidOperationException($"docker compose failed: {ex.Message}", ex);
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
            // best-effort cleanup
        }
    }
}