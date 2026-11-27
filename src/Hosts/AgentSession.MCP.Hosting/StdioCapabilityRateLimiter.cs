using System.Threading.RateLimiting;
using AgentSession.MCP.Core.Context;
using AgentSession.MCP.Protocol.Filters;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.Hosting;

/// <summary>
/// Transport-agnostic per-capability rate limiter for the stdio hosts. Ported from the
/// former HTTP host's <c>HostRateLimiter</c> without the ASP.NET <c>HttpContext.Items</c>
/// rejection signalling (stdio has no HTTP response to decorate).
/// </summary>
public sealed class StdioCapabilityRateLimiter(IOptions<HostingOptions> options) : ICapabilityRateLimiter, IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.Value.RateLimitPermitLimit,
                QueueLimit = options.Value.RateLimitQueueLimit,
                Window = TimeSpan.FromSeconds(options.Value.RateLimitWindowSeconds),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }));

    public async ValueTask<bool> TryAcquireAsync(
        PlatformRequestContext context,
        string operationId,
        CancellationToken cancellationToken)
    {
        using var lease = await _limiter.AcquireAsync(ResolvePartitionKey(context), 1, cancellationToken);
        return lease.IsAcquired;
    }

    private static string ResolvePartitionKey(PlatformRequestContext context) =>
        string.Join('|', Normalize(context.Client.ClientId), Normalize(context.TenantId ?? "none"));

    private static string Normalize(string value)
    {
        var normalized = new string(value.Trim().ToLowerInvariant().Select(character => char.IsAsciiLetterOrDigit(character) ? character : '-').ToArray());
        if (normalized.Length == 0)
            return "unknown";
        return normalized.Length <= 64 ? normalized : normalized[..64];
    }

    public void Dispose() => _limiter.Dispose();
}