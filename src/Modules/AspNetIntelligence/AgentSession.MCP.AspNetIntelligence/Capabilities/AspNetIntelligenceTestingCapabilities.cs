using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Globalization;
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

    private const int MaxRequestPartCount = 100;
    private const int MaxRequestPartContentChars = 1_048_576;

    public async Task<ToolResult<ApiExecutionResultDto>> ExecuteApi(
        string method,
        string route,
        string? body = null,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        Dictionary<string, string>? cookies = null,
        bool dryRun = false,
        string? bodyContentType = null,
        IReadOnlyList<ApiRequestPartDto>? parts = null,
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
            if (!TryResolveRequestContent(body, bodyContentType, parts, verb is "GET", out var previewContent, out var previewError))
            {
                return ToolResult<ApiExecutionResultDto>.Fail(
                    ErrorCodes.InvalidFilter, previewError!, "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
            }

            using var previewDispose = previewContent?.Content;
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
                ContentType: previewContent?.ContentType,
                HasBody: previewContent?.HasBody ?? false,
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

        if (!TryResolveRequestContent(body, bodyContentType, parts, isRead, out var requestContent, out var requestContentError))
        {
            return ToolResult<ApiExecutionResultDto>.Fail(
                ErrorCodes.InvalidFilter, requestContentError!, "api-testing", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
        }

        using var client = _httpClientFactory.CreateClient(isRead ? "readonly" : "mutation");
        client.BaseAddress = new Uri(_options.ExecutionBaseUrl);
        using var ownedRequestContent = requestContent?.Content;
        using var request = new HttpRequestMessage(new HttpMethod(verb), safe.TrimStart('/'));
        if (ownedRequestContent is not null)
            request.Content = ownedRequestContent;
        if (!string.IsNullOrWhiteSpace(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        ApplyAuth(request, auth.Headers, auth.Cookies);

        var stopwatch = Stopwatch.StartNew();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        var cap = Math.Max(0, _limits.ResponseMaxBytes);
        using var bounded = new MemoryStream();
        var buffer = new byte[8192];
        var truncated = false;
        await using (var stream = await response.Content.ReadAsStreamAsync(ct))
        {
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                var remaining = cap - (int)bounded.Length;
                if (read > remaining)
                {
                    if (remaining > 0)
                        bounded.Write(buffer, 0, remaining);
                    truncated = true;
                    break;
                }

                bounded.Write(buffer, 0, read);
            }
        }

        stopwatch.Stop();

        var boundedBytes = bounded.ToArray();
        var responseContentType = response.Content.Headers.ContentType?.ToString();
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        var disposition = GetContentDisposition(response);
        var dispositionFileName = NormalizeFileName(disposition?.FileName ?? disposition?.FileNameStar);
        var responseHeaders = CollectHeaders(response);

        string responseKind;
        string? responseBody = null;
        List<ApiResponseFileDto>? responseFiles = null;
        List<ApiResponsePartDto>? responseParts = null;

        if (boundedBytes.Length == 0)
        {
            responseKind = IsJsonMediaType(mediaType) ? "json" : "text";
            responseBody = string.Empty;
        }
        else
        {
            responseKind = ClassifyResponseKind(response, mediaType, disposition, dispositionFileName);
            if (responseKind is "json" or "text")
            {
                responseBody = responseKind == "text"
                    ? ResolveTextEncoding(response.Content.Headers.ContentType?.CharSet).GetString(boundedBytes)
                    : Encoding.UTF8.GetString(boundedBytes);
            }
            else
            {
                var outputDirectory = _limits.ResponseOutputDirectory;
                if (string.IsNullOrWhiteSpace(outputDirectory))
                {
                    return ToolResult<ApiExecutionResultDto>.Fail(
                        ErrorCodes.NotConfigured,
                        $"McpServer:ResponseOutputDirectory is not configured; the request was dispatched (HTTP {(int)response.StatusCode}) and the response was not captured.",
                        "api-testing",
                        AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotConfigured));
                }

                try
                {
                    var fullOutputDirectory = Path.GetFullPath(outputDirectory);
                    Directory.CreateDirectory(fullOutputDirectory);

                    if (responseKind == "multipart")
                    {
                        var boundary = GetMultipartBoundary(response.Content.Headers.ContentType);
                        var parsedParts = string.IsNullOrEmpty(boundary)
                            ? null
                            : ParseMultipartParts(boundedBytes, boundary);
                        if (parsedParts is { Count: > 0 })
                        {
                            responseParts = [];
                            foreach (var part in parsedParts)
                            {
                                if (IsInlineMultipartContent(part.ContentType))
                                {
                                    responseParts.Add(new ApiResponsePartDto(
                                        part.Name,
                                        part.FileName,
                                        part.ContentType,
                                        part.Headers,
                                        part.Body.Length,
                                        ResolveTextEncoding(part.Charset).GetString(part.Body),
                                        FilePath: null,
                                        ContentBase64: null));
                                }
                                else
                                {
                                    var file = WriteResponseFile(
                                        fullOutputDirectory,
                                        part.Body,
                                        part.FileName,
                                        part.ContentType,
                                        part.ContentType,
                                        part.Headers);
                                    responseParts.Add(new ApiResponsePartDto(
                                        part.Name,
                                        part.FileName,
                                        part.ContentType,
                                        part.Headers,
                                        part.Body.Length,
                                        Content: null,
                                        FilePath: file.Path,
                                        ContentBase64: null));
                                }
                            }
                        }
                        else
                        {
                            var file = WriteResponseFile(
                                fullOutputDirectory,
                                boundedBytes,
                                dispositionFileName,
                                responseContentType,
                                mediaType,
                                responseHeaders);
                            responseFiles = [file];
                            responseKind = "data";
                        }
                    }
                    else
                    {
                        var file = WriteResponseFile(
                            fullOutputDirectory,
                            boundedBytes,
                            dispositionFileName,
                            responseContentType,
                            mediaType,
                            responseHeaders);
                        responseFiles = [file];
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
                {
                    return ToolResult<ApiExecutionResultDto>.Fail(
                        ErrorCodes.NotConfigured,
                        $"McpServer:ResponseOutputDirectory is not configured or unusable ({outputDirectory}): {ex.Message}. The request was dispatched (HTTP {(int)response.StatusCode}) and the response was not captured.",
                        "api-testing",
                        AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotConfigured));
                }
            }
        }

        return ToolResult<ApiExecutionResultDto>.Ok(new ApiExecutionResultDto(
            Mode: isRead ? "readonly" : "mutation",
            DryRun: false,
            Method: verb,
            Route: safe,
            ResolvedPath: safe,
            StatusCode: (int)response.StatusCode,
            Body: responseBody,
            Truncated: truncated,
            ElapsedMs: stopwatch.ElapsedMilliseconds,
            ResponseHeaders: responseHeaders,
            HeaderNames: CollectRequestHeaderNames(headers, bearerToken, cookies),
            ContentType: requestContent?.ContentType,
            HasBody: requestContent?.HasBody ?? false,
            BaseUrlConfigured: true,
            ResponseContentType: responseContentType,
            ResponseKind: responseKind,
            ResponseFiles: responseFiles,
            ResponseParts: responseParts,
            ResponseBodyBase64: null), "api-testing");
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

    private sealed record RequestContentResolution(HttpContent? Content, string? ContentType, bool HasBody);

    private static bool TryResolveRequestContent(
        string? body,
        string? bodyContentType,
        IReadOnlyList<ApiRequestPartDto>? parts,
        bool isRead,
        out RequestContentResolution? resolution,
        out string? error)
    {
        resolution = null;
        error = null;

        if (isRead)
        {
            resolution = new RequestContentResolution(null, null, false);
            return true;
        }

        try
        {
            if (!TryParseBodyContentType(bodyContentType, out var parsedBodyContentType))
            {
                error = "bodyContentType is not a valid media type.";
                return false;
            }

            if (parts is { Count: > 0 })
            {
                if (parts.Count > MaxRequestPartCount)
                {
                    error = $"At most {MaxRequestPartCount} request parts are supported.";
                    return false;
                }

                foreach (var part in parts)
                {
                    if (part is null)
                    {
                        error = "Request parts cannot be null.";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(part.Name))
                    {
                        error = "Each request part requires a non-empty name.";
                        return false;
                    }

                    if (ContainsHeaderUnsafeCharacter(part.Name))
                    {
                        error = "Request part name contains characters that are not allowed in a multipart header.";
                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(part.FileName) && ContainsHeaderUnsafeCharacter(part.FileName))
                    {
                        error = $"Request part '{part.Name}' has a file name that contains characters that are not allowed in a multipart header.";
                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(part.FileContentType)
                        && (!MediaTypeHeaderValue.TryParse(part.FileContentType.Trim(), out var parsedFileContentType)
                            || string.IsNullOrEmpty(parsedFileContentType?.MediaType)))
                    {
                        error = $"Request part '{part.Name}' has an invalid file content type.";
                        return false;
                    }

                    if ((part.Value?.Length ?? 0) + (part.ContentBase64?.Length ?? 0) > MaxRequestPartContentChars)
                    {
                        error = $"Request part '{part.Name}' exceeds the {MaxRequestPartContentChars} character content limit.";
                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(part.ContentBase64))
                    {
                        try
                        {
                            Convert.FromBase64String(part.ContentBase64);
                        }
                        catch (FormatException)
                        {
                            error = $"Request part '{part.Name}' has invalid base64 content.";
                            return false;
                        }
                    }
                }

                if (parsedBodyContentType is not null
                    && string.Equals(parsedBodyContentType.MediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
                {
                    var pairs = parts
                        .Where(part => string.IsNullOrEmpty(part.FileName)
                            && string.IsNullOrEmpty(part.FileContentType)
                            && string.IsNullOrEmpty(part.ContentBase64))
                        .Select(part => new KeyValuePair<string, string>(part.Name, part.Value ?? string.Empty))
                        .ToList();
                    if (pairs.Count == 0)
                    {
                        error = "application/x-www-form-urlencoded requests require at least one name/value part; file parts are not sent as form fields.";
                        return false;
                    }

                    resolution = new RequestContentResolution(
                        new FormUrlEncodedContent(pairs), "application/x-www-form-urlencoded", true);
                    return true;
                }

                var multipart = new MultipartFormDataContent();
                foreach (var part in parts)
                {
                    if (!string.IsNullOrWhiteSpace(part.ContentBase64))
                    {
                        var bytes = Convert.FromBase64String(part.ContentBase64!);
                        var byteContent = new ByteArrayContent(bytes);
                        var fileContentType = string.IsNullOrWhiteSpace(part.FileContentType)
                            ? "application/octet-stream"
                            : part.FileContentType!.Trim();
                        byteContent.Headers.ContentType = MediaTypeHeaderValue.Parse(fileContentType);
                        if (!string.IsNullOrWhiteSpace(part.FileName))
                            multipart.Add(byteContent, part.Name, part.FileName);
                        else
                            multipart.Add(byteContent, part.Name);
                    }
                    else if (!string.IsNullOrWhiteSpace(part.FileName) || !string.IsNullOrWhiteSpace(part.FileContentType))
                    {
                        var fileContentType = string.IsNullOrWhiteSpace(part.FileContentType)
                            ? "text/plain"
                            : part.FileContentType!.Trim();
                        var parsedFileMediaType = MediaTypeHeaderValue.Parse(fileContentType);
                        if (parsedFileMediaType.CharSet is null)
                            parsedFileMediaType.CharSet = Encoding.UTF8.WebName;
                        var textContent = new StringContent(part.Value ?? string.Empty, Encoding.UTF8);
                        textContent.Headers.ContentType = parsedFileMediaType;
                        if (!string.IsNullOrWhiteSpace(part.FileName))
                            multipart.Add(textContent, part.Name, part.FileName);
                        else
                            multipart.Add(textContent, part.Name);
                    }
                    else
                    {
                        multipart.Add(new StringContent(part.Value ?? string.Empty), part.Name);
                    }
                }

                resolution = new RequestContentResolution(multipart, "multipart/form-data", true);
                return true;
            }

            if (!string.IsNullOrEmpty(body))
            {
                var mediaType = parsedBodyContentType?.MediaType ?? "application/json";
                var content = new StringContent(body, Encoding.UTF8, mediaType);
                if (parsedBodyContentType is { Parameters.Count: > 0 })
                    content.Headers.ContentType = parsedBodyContentType;
                var resolvedContentType = string.IsNullOrWhiteSpace(bodyContentType)
                    ? "application/json"
                    : bodyContentType!.Trim();
                resolution = new RequestContentResolution(content, resolvedContentType, true);
                return true;
            }

            resolution = new RequestContentResolution(null, null, false);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            error = "Request content could not be built from the supplied body or parts.";
            return false;
        }
    }

    private static bool ContainsHeaderUnsafeCharacter(string value) =>
        value.Any(c => c is '"' or '\r' or '\n' || char.IsControl(c));

    private static bool TryParseBodyContentType(string? raw, out MediaTypeHeaderValue? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(raw))
            return true;
        return MediaTypeHeaderValue.TryParse(raw.Trim(), out parsed)
            && parsed is not null
            && !string.IsNullOrEmpty(parsed.MediaType);
    }

    private sealed record ParsedMultipartPart(
        string Name,
        string? FileName,
        string? ContentType,
        string? Charset,
        IReadOnlyDictionary<string, string> Headers,
        byte[] Body);

    private static bool IsJsonMediaType(string? mediaType) =>
        !string.IsNullOrEmpty(mediaType)
        && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)
            || (mediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase)
                && mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)));

    private static bool IsXmlMediaType(string? mediaType) =>
        !string.IsNullOrEmpty(mediaType)
        && (mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("text/xml", StringComparison.OrdinalIgnoreCase)
            || (mediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase)
                && mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)));

    private static bool IsInlineMultipartContent(string? mediaType) =>
        mediaType is null
        || mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
        || IsJsonMediaType(mediaType)
        || IsXmlMediaType(mediaType);

    private static Encoding ResolveTextEncoding(string? charset)
    {
        if (string.IsNullOrWhiteSpace(charset))
            return Encoding.UTF8;
        try
        {
            return Encoding.GetEncoding(charset.Trim().Trim('"'));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
        catch (NotSupportedException)
        {
            return Encoding.UTF8;
        }
    }

    private static bool IsChunkedWithoutLength(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentLength is not null)
            return false;
        if (response.Headers.TransferEncodingChunked == true)
            return true;
        return response.Headers.TryGetValues("Transfer-Encoding", out var values)
            && values.Any(value => value.Split(',').Any(
                token => token.Trim().Equals("chunked", StringComparison.OrdinalIgnoreCase)));
    }

    private static string ClassifyResponseKind(
        HttpResponseMessage response,
        string? mediaType,
        ContentDispositionHeaderValue? disposition,
        string? dispositionFileName)
    {
        if (!string.IsNullOrEmpty(mediaType) && mediaType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            return "multipart";
        if (disposition is not null
            && string.Equals(disposition.DispositionType?.Trim('"'), "attachment", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(dispositionFileName))
            return "files";
        if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
            return "stream";
        if (IsJsonMediaType(mediaType))
            return "json";
        if (!string.IsNullOrEmpty(mediaType) && mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
            return "text";
        if (IsChunkedWithoutLength(response))
            return "stream";
        return "data";
    }

    private static ContentDispositionHeaderValue? GetContentDisposition(HttpResponseMessage response)
    {
        if (!response.Content.Headers.TryGetValues("Content-Disposition", out var values))
            return null;
        foreach (var value in values)
        {
            if (ContentDispositionHeaderValue.TryParse(value, out var parsed) && parsed is not null)
                return parsed;
        }

        return null;
    }

    private static string? GetMultipartBoundary(MediaTypeHeaderValue? contentType)
    {
        var boundary = contentType?.Parameters
            .FirstOrDefault(parameter => string.Equals(parameter.Name, "boundary", StringComparison.OrdinalIgnoreCase))
            ?.Value;
        if (string.IsNullOrWhiteSpace(boundary))
            return null;
        var normalized = boundary.Trim().Trim('"');
        return normalized.Length is 0 or > 70 ? null : normalized;
    }

    private static List<ParsedMultipartPart>? ParseMultipartParts(byte[] body, string boundary)
    {
        var delimiter = Encoding.ASCII.GetBytes("--" + boundary);
        var first = IndexOfDelimiter(body, delimiter, 0);
        if (first < 0)
            return null;

        var parts = new List<ParsedMultipartPart>();
        var position = first;
        while (true)
        {
            var afterDelimiter = position + delimiter.Length;
            if (afterDelimiter + 1 < body.Length
                && body[afterDelimiter] == (byte)'-'
                && body[afterDelimiter + 1] == (byte)'-')
                break;

            afterDelimiter = SkipLineBreak(body, afterDelimiter);
            var next = IndexOfDelimiter(body, delimiter, afterDelimiter);
            var end = next < 0 ? body.Length : next;
            if (next >= 0)
            {
                if (end >= 2 && body[end - 2] == (byte)'\r' && body[end - 1] == (byte)'\n')
                    end -= 2;
                else if (end >= 1 && body[end - 1] == (byte)'\n')
                    end -= 1;
            }

            if (end > afterDelimiter)
            {
                var partBytes = new byte[end - afterDelimiter];
                Array.Copy(body, afterDelimiter, partBytes, 0, partBytes.Length);
                parts.Add(ParseMultipartPart(partBytes));
            }

            if (next < 0)
                break;
            position = next;
        }

        return parts;
    }

    private static ParsedMultipartPart ParseMultipartPart(byte[] partBytes)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bodyStart = 0;
        var separator = IndexOfBytes(partBytes, Encoding.ASCII.GetBytes("\r\n\r\n"), 0);
        var separatorLength = 4;
        if (separator < 0)
        {
            separator = IndexOfBytes(partBytes, Encoding.ASCII.GetBytes("\n\n"), 0);
            separatorLength = 2;
        }

        if (separator >= 0)
        {
            bodyStart = separator + separatorLength;
            var headerText = Encoding.UTF8.GetString(partBytes, 0, separator);
            foreach (var rawLine in headerText.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                if (line.Length == 0)
                    continue;
                var colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;
                var name = line[..colon].Trim();
                var value = line[(colon + 1)..].Trim();
                headers[name] = value;
            }
        }

        var partBody = new byte[partBytes.Length - bodyStart];
        Array.Copy(partBytes, bodyStart, partBody, 0, partBody.Length);

        var partName = string.Empty;
        string? fileName = null;
        if (headers.TryGetValue("Content-Disposition", out var dispositionValue)
            && ContentDispositionHeaderValue.TryParse(dispositionValue, out var disposition)
            && disposition is not null)
        {
            partName = NormalizeFileName(disposition.Name) ?? string.Empty;
            fileName = NormalizeFileName(disposition.FileName ?? disposition.FileNameStar);
        }

        string? partContentType = null;
        string? partCharset = null;
        if (headers.TryGetValue("Content-Type", out var contentTypeValue)
            && MediaTypeHeaderValue.TryParse(contentTypeValue, out var parsedContentType)
            && parsedContentType is not null)
        {
            partContentType = parsedContentType.MediaType;
            partCharset = parsedContentType.CharSet;
        }

        return new ParsedMultipartPart(partName, fileName, partContentType, partCharset, headers, partBody);
    }

    private static int IndexOfBytes(byte[] source, byte[] pattern, int startIndex)
    {
        if (pattern.Length == 0 || source.Length < pattern.Length)
            return -1;
        var start = Math.Max(0, startIndex);
        if (start >= source.Length)
            return -1;
        var relative = new ReadOnlySpan<byte>(source, start, source.Length - start).IndexOf(pattern);
        return relative < 0 ? -1 : start + relative;
    }

    private static int IndexOfDelimiter(byte[] body, byte[] delimiter, int startIndex)
    {
        var search = Math.Max(0, startIndex);
        while (true)
        {
            var index = IndexOfBytes(body, delimiter, search);
            if (index < 0)
                return -1;
            if (index == 0 || body[index - 1] == (byte)'\n')
                return index;
            search = index + 1;
        }
    }

    private static int SkipLineBreak(byte[] body, int index)
    {
        if (index + 1 < body.Length && body[index] == (byte)'\r' && body[index + 1] == (byte)'\n')
            return index + 2;
        if (index < body.Length && body[index] == (byte)'\n')
            return index + 1;
        return index;
    }

    private static string? NormalizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;
        var trimmed = fileName.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
            trimmed = trimmed[1..^1].Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static string SanitizeFileName(string fileName)
    {
        var normalized = fileName.Replace('\\', '/');
        var lastSlash = normalized.LastIndexOf('/');
        if (lastSlash >= 0)
            normalized = normalized[(lastSlash + 1)..];
        var invalid = Path.GetInvalidFileNameChars();
        var chars = normalized.Select(c => invalid.Contains(c) || c is '/' or '\\' ? '_' : c).ToArray();
        var sanitized = new string(chars).Trim();
        return sanitized is "." or ".." ? string.Empty : sanitized;
    }

    private static string MapExtension(string? mediaType)
    {
        var normalized = mediaType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized))
            return ".bin";
        if (IsJsonMediaType(normalized))
            return ".json";
        if (IsXmlMediaType(normalized))
            return ".xml";
        return normalized switch
        {
            "application/pdf" => ".pdf",
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            "image/gif" => ".gif",
            "image/webp" => ".webp",
            "application/zip" => ".zip",
            "application/octet-stream" => ".bin",
            "text/event-stream" => ".txt",
            "text/plain" => ".txt",
            "text/csv" => ".csv",
            "text/html" => ".html",
            _ => ".bin"
        };
    }

    private static ApiResponseFileDto WriteResponseFile(
        string outputDirectory,
        byte[] bytes,
        string? originalFileName,
        string? contentType,
        string? mediaType,
        IReadOnlyDictionary<string, string>? headers)
    {
        var prefix = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N")[..8];
        var normalizedOriginal = NormalizeFileName(originalFileName);
        var mappedExtension = MapExtension(mediaType);
        string generatedName;
        if (!string.IsNullOrEmpty(normalizedOriginal))
        {
            var sanitized = SanitizeFileName(normalizedOriginal);
            if (string.IsNullOrEmpty(sanitized))
                sanitized = "response";
            if (string.IsNullOrEmpty(Path.GetExtension(sanitized)))
                sanitized += mappedExtension;
            generatedName = $"{prefix}-{sanitized}";
        }
        else
        {
            generatedName = $"{prefix}{mappedExtension}";
        }

        var path = Path.Combine(outputDirectory, generatedName);
        File.WriteAllBytes(path, bytes);
        return new ApiResponseFileDto(
            path,
            generatedName,
            normalizedOriginal,
            contentType,
            headers,
            bytes.Length);
    }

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



