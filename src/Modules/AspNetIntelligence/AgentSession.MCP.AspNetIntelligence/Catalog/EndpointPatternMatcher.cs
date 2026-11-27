using AgentSession.MCP.AspNetIntelligence.Contracts.Api;

namespace AgentSession.MCP.AspNetIntelligence.Catalog;

public sealed class EndpointPatternMatcher
{
    public IReadOnlyList<ApiOperationDto> Resolve(string patterns, IReadOnlyList<ApiOperationDto> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        if (string.IsNullOrWhiteSpace(patterns))
            return [];

        var tokens = patterns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var matches = new Dictionary<string, ApiOperationDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var token in tokens)
        {
            foreach (var endpoint in endpoints)
            {
                if (MatchesToken(token, endpoint))
                    matches[Key(endpoint)] = endpoint;
            }
        }

        return matches.Values
            .OrderBy(e => e.Method, StringComparer.Ordinal)
            .ThenBy(e => e.Route, StringComparer.Ordinal)
            .ToList();
    }

    private static bool MatchesToken(string token, ApiOperationDto endpoint)
    {
        var (method, path) = SplitToken(token);
        if (method is not null && !endpoint.Method.Equals(method, StringComparison.OrdinalIgnoreCase))
            return false;

        return MatchSegments(path, endpoint.Route);
    }

    private static (string? method, string path) SplitToken(string token)
    {
        var firstSpace = token.IndexOf(' ');
        if (firstSpace < 0)
            return (null, token);

        var prefix = token[..firstSpace];
        var rest = token[(firstSpace + 1)..].Trim();
        var isMethod = prefix.Length <= 10 && prefix.All(char.IsUpper);
        return isMethod ? (prefix.ToUpperInvariant(), rest) : (null, token);
    }

    private static bool MatchSegments(string pattern, string route)
    {
        var patternSegments = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var routeSegments = route.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var p = 0;
        var r = 0;
        while (p < patternSegments.Length)
        {
            var ps = patternSegments[p];
            if (ps == "*")
            {
                p++;
                if (p == patternSegments.Length)
                    return r < routeSegments.Length;

                while (r < routeSegments.Length && !SegmentEquals(patternSegments[p], routeSegments[r]))
                    r++;

                continue;
            }

            if (r >= routeSegments.Length || !SegmentEquals(ps, routeSegments[r]))
                return false;

            p++;
            r++;
        }

        return r == routeSegments.Length;
    }

    private static bool SegmentEquals(string pattern, string segment)
    {
        if (!pattern.Contains('*'))
            return pattern.Equals(segment, StringComparison.OrdinalIgnoreCase);

        var parts = pattern.Split('*');
        var searchFrom = 0;
        foreach (var part in parts)
        {
            if (part.Length == 0)
                continue;

            var index = segment.IndexOf(part, searchFrom, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return false;

            searchFrom = index + part.Length;
        }

        return true;
    }

    private static string Key(ApiOperationDto endpoint)
    {
        var route = endpoint.Route.TrimEnd('/');
        return $"{endpoint.Method.ToUpperInvariant()}|{route}";
    }
}