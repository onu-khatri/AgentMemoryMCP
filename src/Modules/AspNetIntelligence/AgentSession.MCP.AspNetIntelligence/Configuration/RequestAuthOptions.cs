namespace AgentSession.MCP.AspNetIntelligence.Configuration;

/// <summary>
/// Request authentication/headers the MCP server applies to every outgoing request to the target application.
/// Values are supplied by the consuming project via its .opencode/opencode.json (aspnet_intel environment block).
/// </summary>
public sealed class RequestAuthOptions
{
    public const string Section = "RequestAuth";

    /// <summary>JSON object of header name -&gt; value that is always attached to target-app requests.</summary>
    public string DefaultHeadersJson { get; set; } = "{}";

    /// <summary>JSON object of cookie name -&gt; value that is always attached to target-app requests (merged into a single Cookie header).</summary>
    public string DefaultCookiesJson { get; set; } = "{}";

    /// <summary>JSON array of header names that must be present (from the defaults or the caller) before a request executes.</summary>
    public string MandatoryHeadersJson { get; set; } = "[]";

    /// <summary>
    /// Optional runtime token retrieval. When Url is set, the MCP fetches a fresh bearer token from the target
    /// app (instead of relying on a statically embedded secret), extracts it from the response using TokenJsonPath,
    /// and attaches it to every outgoing request. No secret is stored in configuration.
    /// </summary>
    public TokenProviderOptions TokenProvider { get; set; } = new();
}

public sealed class TokenProviderOptions
{
    /// <summary>Absolute or base-relative URL of the token endpoint (e.g. https://.../api/usecase/GenerateTokenUseCase/GenerateToken).</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>HTTP method for the token request (default POST).</summary>
    public string Method { get; set; } = "POST";

    /// <summary>JSON request body to POST (e.g. {"ConfigToPick":"Default"}). Empty body if unset.</summary>
    public string RequestBodyJson { get; set; } = string.Empty;

    /// <summary>JSON path used to navigate to the token value in the response (e.g. "Token" or "[0].Token").</summary>
    public string TokenJsonPath { get; set; } = "Token";

    /// <summary>Header name used to attach the token to outgoing requests.</summary>
    public string HeaderName { get; set; } = "X-Auth-Request-Access-Token";

    /// <summary>When true, the token is attached as "Authorization: Bearer &lt;token&gt;" instead of a custom header.</summary>
    public bool UseAuthorizationHeader { get; set; }

    /// <summary>Cache the fetched token for this many seconds before re-fetching (0 = fetch per request).</summary>
    public int CacheSeconds { get; set; } = 300;
}