using System.Text;
using System.Text.Json;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Security;

/// <summary>
/// Retrieves a bearer token at runtime from a project-configured endpoint and extracts the token value from the
/// response using a project-configured JSON path. The token is cached briefly (CacheSeconds) to avoid re-fetching
/// on every request. No secret is ever stored in configuration.
/// </summary>
public sealed class TokenProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<TargetAppOptions> targetAppOptions,
    IOptions<RequestAuthOptions> requestAuthOptions) : ITokenProvider
{
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly TargetAppOptions _targetApp = targetAppOptions.Value;
    private readonly TokenProviderOptions _options = requestAuthOptions.Value.TokenProvider;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _cachedToken;
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Url);

    /// <summary>Fetches (or returns the cached) token. Returns null on any failure (callers then fall back to static auth).</summary>
    public async Task<string?> GetTokenAsync(CancellationToken ct)
    {
        if (!IsConfigured)
            return null;

        await _gate.WaitAsync(ct);
        try
        {
            if (_cachedToken is not null && _options.CacheSeconds > 0 &&
                DateTimeOffset.UtcNow - _cachedAt < TimeSpan.FromSeconds(_options.CacheSeconds))
            {
                return _cachedToken;
            }

            var token = await FetchAsync(ct);
            if (!string.IsNullOrWhiteSpace(token))
            {
                _cachedToken = token;
                _cachedAt = DateTimeOffset.UtcNow;
            }

            return token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> FetchAsync(CancellationToken ct)
    {
        using var client = _httpClientFactory.CreateClient("token");
        client.BaseAddress = new Uri(_targetApp.ExecutionBaseUrl);

        using var request = new HttpRequestMessage(new HttpMethod(NormalizeMethod(_options.Method)), _options.Url.TrimStart('/'));
        if (!string.IsNullOrWhiteSpace(_options.RequestBodyJson))
            request.Content = new StringContent(_options.RequestBodyJson, Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        return ExtractToken(json, _options.TokenJsonPath);
    }

    private static string NormalizeMethod(string method)
    {
        var m = method.Trim().ToUpperInvariant();
        return string.IsNullOrWhiteSpace(m) ? "POST" : m;
    }

    /// <summary>
    /// Navigates a JSON document using a dot/bracket path: "Token", "a.b", "[0].Token", "a[2].value".
    /// Returns the string/number value at the path or null when the path is not present.
    /// </summary>
    public static string? ExtractToken(string json, string path)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var current = doc.RootElement;

            foreach (var raw in SplitPath(path))
            {
                JsonElement next;
                if (raw.IsArrayIndex && current.ValueKind == JsonValueKind.Array &&
                    int.TryParse(raw.IndexText, out var idx) && idx >= 0)
                {
                    if (idx >= current.GetArrayLength())
                        return null;
                    next = current[idx];
                }
                else if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(raw.Text, out var prop))
                {
                    next = prop;
                }
                else
                {
                    return null;
                }

                current = next;
            }

            return current.ValueKind switch
            {
                JsonValueKind.String => current.GetString(),
                JsonValueKind.Number => current.GetRawText(),
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }

    private static IEnumerable<PathPart> SplitPath(string path) =>
        path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(seg => new PathPart(seg));
}

internal readonly record struct PathPart(string Text)
{
    public bool IsArrayIndex => Text.StartsWith('[') && Text.EndsWith(']');

    public string IndexText => IsArrayIndex ? Text[1..^1] : Text;
}