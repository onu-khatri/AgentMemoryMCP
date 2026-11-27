namespace AgentSession.MCP.AspNetIntelligence.Catalog;

public static class RouteKey
{
    public static string Format(string method, string route) =>
        $"{NormalizeMethod(method)} {Normalize(route)}";

    public static string Normalize(string route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return "/";
        }

        var value = route.Trim();
        if (value[0] != '/')
        {
            value = "/" + value;
        }

        while (value.Length > 1 && value[^1] == '/')
        {
            value = value[..^1];
        }

        return value;
    }

    private static string NormalizeMethod(string method) =>
        string.IsNullOrWhiteSpace(method) ? "GET" : method.Trim().ToUpperInvariant();
}