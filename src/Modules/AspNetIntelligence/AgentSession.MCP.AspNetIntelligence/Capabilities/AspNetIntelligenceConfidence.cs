using AgentSession.MCP.Core.Tooling;

namespace AgentSession.MCP.AspNetIntelligence.Capabilities;

internal static class AspNetIntelligenceConfidence
{
    public static string ForFailure(string code) => code switch
    {
        ErrorCodes.NotFound or ErrorCodes.InvalidFilter or ErrorCodes.InvalidRoute or
        ErrorCodes.ForbiddenByPolicy or ErrorCodes.TestDatabaseNotConfirmed or
        ErrorCodes.NotAuthorized => "medium",
        _ => "low"
    };

    public static string ForSuccess(IReadOnlyList<string>? warnings = null, bool derived = false) =>
        derived || warnings is { Count: > 0 } ? "medium" : "high";
}
