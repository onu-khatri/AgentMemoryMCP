using System.Security.Cryptography;
using System.Text;

namespace AgentSession.MCP.AspNetIntelligence.Caching;

/// <summary>Content-based fingerprints used to detect stale discovery metadata.</summary>
internal static class DiscoveryFingerprint
{
    public static string Compute(string canonical) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
}