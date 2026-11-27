using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using McpServerOptions = AgentSession.MCP.AspNetIntelligence.Configuration.McpServerOptions;

namespace AgentSession.MCP.AspNetIntelligence.Capabilities;

internal sealed class TestingCapabilities(
    IHttpClientFactory httpClientFactory,
    IOptions<TargetAppOptions> options,
    IOptions<McpServerOptions> limits,
    IOptions<SqlOptions> sqlOptions,
    SnapshotParser snapshotParser,
    AuditLogger audit,
    IRequestAuth requestAuth) : IAspNetIntelligenceTestingCapabilities
{
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly TargetAppOptions _options = options.Value;
    private readonly McpServerOptions _limits = limits.Value;
    private readonly IOptions<SqlOptions> _sqlOptions = sqlOptions;
    private readonly AuditLogger _audit = audit;
    private readonly IRequestAuth _requestAuth = requestAuth;

    public async Task<ToolResult<ApiExecutionResultDto>> ExecuteApi(
        string method,
        string route,
        string? body = null,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        Dictionary<string, string>? cookies = null,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        _audit.ToolInvoked("execute_api", null, didMutate: !dryRun && !method.Equals("GET", StringComparison.OrdinalIgnoreCase));

        var verb = method.Trim().ToUpperInvariant();
        var safe = SanitizeRoute(route);
        if (safe is null)
        {
            return ToolResult<ApiExecutionResultDto>.Fail(ErrorCodes.InvalidRoute, "route must be relative and start with '/'", "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidRoute));
        }

        var baseUrlConfigured = !string.IsNullOrWhiteSpace(_options.ExecutionBaseUrl);

        if (dryRun)
        {
            return ToolResult<ApiExecutionResultDto>.Ok(new ApiExecutionResultDto(
                Mode: "preview",
                DryRun: true,
                Method: verb,
                Route: safe,
                ResolvedPath: safe,
                StatusCode: null,
                Body: null,
                Truncated: false,
                ElapsedMs: null,
                ResponseHeaders: null,
                HeaderNames: CollectRequestHeaderNames(headers, bearerToken, cookies),
                ContentType: string.IsNullOrEmpty(body) ? null : "application/json",
                HasBody: !string.IsNullOrEmpty(body),
                BaseUrlConfigured: baseUrlConfigured), "api-testing");
        }

        if (verb is "DELETE")
        {
            return ToolResult<ApiExecutionResultDto>.Fail(
                ErrorCodes.ForbiddenByPolicy, "DELETE is forbidden by the mutation policy.", "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.ForbiddenByPolicy));
        }

        var isRead = verb is "GET";
        if (!isRead && verb is not ("POST" or "PUT" or "PATCH"))
        {
            return ToolResult<ApiExecutionResultDto>.Fail(ErrorCodes.InvalidRoute, "Only GET for reads and POST/PUT/PATCH for mutations are supported.", "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidRoute));
        }

        if (!isRead && !_sqlOptions.Value.TestDatabaseConfirmed)
        {
            return ToolResult<ApiExecutionResultDto>.Fail(
                ErrorCodes.TestDatabaseNotConfirmed, "Test database not confirmed; set Sql:TestDatabaseConfirmed=true after verifying the target catalog.", "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.TestDatabaseNotConfirmed));
        }

        if (!baseUrlConfigured)
        {
            return ToolResult<ApiExecutionResultDto>.Fail(
                ErrorCodes.SourceUnavailable, "TargetApp:ExecutionBaseUrl is not configured; API execution is unavailable.", "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }

        var auth = await _requestAuth.ResolveAsync(headers, cookies, ct);
        if (auth.Error is not null)
        {
            return ToolResult<ApiExecutionResultDto>.Fail(ErrorCodes.NotAuthorized, auth.Error, "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotAuthorized));
        }

        using var client = _httpClientFactory.CreateClient(isRead ? "readonly" : "mutation");
        client.BaseAddress = new Uri(_options.ExecutionBaseUrl);
        using var request = new HttpRequestMessage(new HttpMethod(verb), safe.TrimStart('/'));
        if (!string.IsNullOrEmpty(body) && !isRead)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        ApplyAuth(request, auth.Headers, auth.Cookies);

        var stopwatch = Stopwatch.StartNew();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        var responseBody = new StringBuilder();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[8192];
        int total = 0, read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > _limits.ResponseMaxBytes)
                break;
            responseBody.Append(Encoding.UTF8.GetString(buffer, 0, Math.Min(read, _limits.ResponseMaxBytes - (total - read))));
        }

        stopwatch.Stop();

        return ToolResult<ApiExecutionResultDto>.Ok(new ApiExecutionResultDto(
            Mode: isRead ? "readonly" : "mutation",
            DryRun: false,
            Method: verb,
            Route: safe,
            ResolvedPath: safe,
            StatusCode: (int)response.StatusCode,
            Body: responseBody.ToString(),
            Truncated: total > _limits.ResponseMaxBytes,
            ElapsedMs: stopwatch.ElapsedMilliseconds,
            ResponseHeaders: CollectHeaders(response),
            HeaderNames: CollectRequestHeaderNames(headers, bearerToken, cookies),
            ContentType: string.IsNullOrEmpty(body) ? null : "application/json",
            HasBody: !string.IsNullOrEmpty(body),
            BaseUrlConfigured: true), "api-testing");
    }

    public ToolResult<StatusValidationDto> ValidateResponseStatus(int expectedStatus, int actualStatus)
    {
        _audit.ToolInvoked("validate_response_status", null, didMutate: false);
        var ok = expectedStatus == actualStatus;
        return ToolResult<StatusValidationDto>.Ok(new StatusValidationDto(ok, expectedStatus, actualStatus,
            ok ? "status matches" : $"expected {expectedStatus} but got {actualStatus}"), "api-testing");
    }

    public ToolResult<string> GenerateReport(
        ReportKind kind,
        IReadOnlyList<BugFindingDto>? findings = null,
        string? method = null,
        string? route = null,
        IReadOnlyList<string>? requiredParameters = null)
    {
        _audit.ToolInvoked("generate_report", null, didMutate: false);

        return kind switch
        {
            ReportKind.Bug => ToolResult<string>.Ok(GenerateBugReport(findings ?? []), "api-testing"),
            ReportKind.SchemaInventory => GenerateSchemaInventoryReport(),
            ReportKind.EndpointScenarios => GenerateEndpointScenarios(method, route, requiredParameters ?? []),
            _ => ToolResult<string>.Fail(ErrorCodes.InvalidFilter, "unsupported report kind", "reporting", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter))
        };
    }

    private ToolResult<string> GenerateSchemaInventoryReport()
    {
        var model = snapshotParser.Parse();
        if (model is null)
        {
            return ToolResult<string>.Fail(ErrorCodes.SnapshotMissing, "snapshot not found", "reporting", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SnapshotMissing));
        }

        var sb = new StringBuilder();
        sb.AppendLine("| Schema | Table | Columns | PK | FK | Indexes |");
        sb.AppendLine("|--------|-------|---------|----|----|---------|");
        foreach (var t in model.Tables.OrderBy(t => t.Schema).ThenBy(t => t.Name))
        {
            sb.AppendLine($"| {t.Schema} | {t.Name} | {t.Columns.Count} | {t.PrimaryKey?.Columns.Count ?? 0} | {t.ForeignKeys.Count} | {t.Indexes.Count} |");
        }

        return ToolResult<string>.Ok(sb.ToString(), "ef-migration-snapshot", warnings: model.Warnings, confidence: AspNetIntelligenceConfidence.ForSuccess(model.Warnings));
    }

    private static string GenerateBugReport(IReadOnlyList<BugFindingDto> findings)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Endpoint | Severity | Expected | Actual | Repro steps | Recommendation |");
        sb.AppendLine("|----------|----------|----------|--------|-------------|----------------|");
        foreach (var f in findings)
        {
            sb.AppendLine($"| {f.Endpoint} | {f.Severity} | {f.Expected} | {f.Actual} | {f.ReproSteps} | {f.Recommendation} |");
        }

        return sb.ToString();
    }

    private static ToolResult<string> GenerateEndpointScenarios(
        string? method, string? route, IReadOnlyList<string> requiredParameters)
    {
        if (string.IsNullOrWhiteSpace(method) || string.IsNullOrWhiteSpace(route))
        {
            return ToolResult<string>.Fail(ErrorCodes.InvalidFilter, "method and route are required for endpoint_scenarios", "reporting", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
        }

        var verb = method.ToUpperInvariant();
        var happyQuery = requiredParameters.Count == 0
            ? string.Empty
            : "?" + string.Join("&", requiredParameters.Select(p => $"{p}=1"));
        var missing = requiredParameters.Skip(1).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("| Scenario | Request | Expected status | Notes |");
        sb.AppendLine("|----------|---------|-----------------|-------|");
        sb.AppendLine($"| Happy path | {verb} {route}{happyQuery} | 2xx | Uses concrete valid values for required parameters. |");
        sb.AppendLine($"| Missing required parameter | {verb} {route} without {string.Join(',', missing.Count > 0 ? missing : requiredParameters)} | 400 | Expect validation failure. |");
        sb.AppendLine($"| Unauthenticated | {verb} {route} without credentials | 401/403 | Expect rejection. |");

        var boundary = requiredParameters.Where(LooksNumericOrDate).ToList();
        if (boundary.Count > 0)
        {
            var boundaryQuery = "?" + string.Join("&", boundary.Select(p =>
                $"{p}={(LooksDate(p) ? "0001-01-01" : "-2147483648")}"));
            sb.AppendLine($"| Boundary values | {verb} {route}{boundaryQuery} | 400 | Boundary values for numeric/date parameters. |");
        }

        return ToolResult<string>.Ok(sb.ToString(), "api-testing");
    }

    private static bool LooksNumericOrDate(string name) =>
        name.Contains("id", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("count", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("amount", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("number", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("date", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("time", StringComparison.OrdinalIgnoreCase);

    private static bool LooksDate(string name) =>
        name.Contains("date", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("time", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, string> CollectHeaders(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in response.Headers)
            headers[name] = string.Join(", ", values);
        foreach (var (name, values) in response.Content.Headers)
            headers[name] = string.Join(", ", values);
        return headers;
    }

    private static IReadOnlyList<string> CollectRequestHeaderNames(
        IReadOnlyDictionary<string, string>? headers, string? bearerToken, IReadOnlyDictionary<string, string>? cookies)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in headers is null ? Enumerable.Empty<string>() : headers.Keys)
            names.Add(name);
        if (!string.IsNullOrWhiteSpace(bearerToken))
            names.Add("Authorization");
        if (cookies is { Count: > 0 })
            names.Add("Cookie");
        return names.ToList();
    }

    private static void ApplyAuth(HttpRequestMessage request, IReadOnlyDictionary<string, string> headers, IReadOnlyDictionary<string, string> cookies)
    {
        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);

        if (cookies.Count > 0)
            request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));
    }

    private static string? SanitizeRoute(string route)
    {
        if (string.IsNullOrWhiteSpace(route) || !route.StartsWith('/'))
        {
            return null;
        }

        return route.StartsWith("//", StringComparison.Ordinal) ? null : route;
    }
}



