using System.Text.Json;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.Core.Tooling;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Security;

/// <summary>
/// Resolves the effective request headers/cookies for a target-app call: merges the configured defaults
/// (from .opencode/opencode.json) with call-time key-value pairs supplied by the agent, and reports any
/// missing mandatory headers.
/// </summary>
public sealed class RequestAuth : IRequestAuth
{
    private readonly RequestAuthOptions _options;
    private readonly ITokenProvider? _tokenProvider;

    public RequestAuth(IOptions<RequestAuthOptions> options, ITokenProvider? tokenProvider = null)
    {
        _options = options.Value;
        _tokenProvider = tokenProvider;
    }

    public async Task<ResolvedAuth> ResolveAsync(CancellationToken ct = default) =>
        await ResolveAsync(null, null, ct);

    public async Task<ResolvedAuth> ResolveAsync(
        Dictionary<string, string>? headers,
        Dictionary<string, string>? cookies,
        CancellationToken ct = default)
    {
        var auth = Resolve(headers, cookies);

        if (_tokenProvider?.IsConfigured == true)
        {
            var token = await _tokenProvider.GetTokenAsync(ct);
            if (!string.IsNullOrWhiteSpace(token))
            {
                var cfg = _options.TokenProvider;
                if (cfg.UseAuthorizationHeader)
                    auth.Headers["Authorization"] = $"Bearer {token}";
                else
                    auth.Headers[cfg.HeaderName] = token;

                // A successfully fetched token satisfies the mandatory-header requirement.
                auth = new ResolvedAuth(auth.Headers, auth.Cookies, null);
            }
        }

        return auth;
    }

    public ResolvedAuth Resolve(
        Dictionary<string, string>? headers = null,
        Dictionary<string, string>? cookies = null)
    {
        var errors = new List<string>();

        var effectiveHeaders = ParseObject(_options.DefaultHeadersJson, errors, "DefaultHeadersJson");
        var effectiveCookies = ParseObject(_options.DefaultCookiesJson, errors, "DefaultCookiesJson");
        var mandatory = ParseArray(_options.MandatoryHeadersJson, errors, "MandatoryHeadersJson");

        MergeOverrides(effectiveHeaders, headers);
        MergeOverrides(effectiveCookies, cookies);

        var missing = mandatory
            .Where(m => !effectiveHeaders.ContainsKey(m))
            .ToList();

        if (missing.Count > 0)
        {
            errors.Add($"Missing mandatory request header(s): {string.Join(", ", missing)}");
        }

        return new ResolvedAuth(effectiveHeaders, effectiveCookies,
            errors.Count > 0 ? string.Join("; ", errors) : null);
    }

    private static void MergeOverrides(Dictionary<string, string> target, Dictionary<string, string>? overrides)
    {
        if (overrides is null)
            return;

        foreach (var (name, value) in overrides)
        {
            if (!string.IsNullOrWhiteSpace(name))
                target[name] = value ?? string.Empty;
        }
    }

    private static Dictionary<string, string> ParseObject(string? json, List<string> errors, string fieldName)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json))
            return result;

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (parsed is null)
                return result;

            foreach (var (name, value) in parsed)
            {
                if (!string.IsNullOrWhiteSpace(name))
                    result[name] = value ?? string.Empty;
            }

            return result;
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid {fieldName} JSON: {ExceptionDetails.Format(ex)}");
            return result;
        }
    }

    private static List<string> ParseArray(string? json, List<string> errors, string fieldName)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(json))
            return result;

        try
        {
            var parsed = JsonSerializer.Deserialize<List<string>>(json);
            if (parsed is null)
                return result;

            result.AddRange(parsed.Where(x => !string.IsNullOrWhiteSpace(x)));
            return result;
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid {fieldName} JSON: {ExceptionDetails.Format(ex)}");
            return result;
        }
    }
}