using System.Net;
using System.Text;
using AgentSession.MCP.AspNetIntelligence.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.DatabaseQuery.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class ExecuteApiRequestBuildingTests
{
    [Fact]
    public async Task MultipartFileUpload_BuildsMultipartWithBoundaryFileNameAndContentType()
    {
        var fileBytes = new byte[] { 0x00, 0x01, 0x02, 0xFF, 0xFE, 0x41 };
        var parts = new List<ApiRequestPartDto>
        {
            new("file", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: Convert.ToBase64String(fileBytes))
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("multipart/form-data", result.Data!.ContentType);
        Assert.True(result.Data.HasBody);
        Assert.Equal(1, handler.InvocationCount);
        var captured = handler.LastRequest!;
        Assert.Equal("multipart/form-data", captured.ContentMediaType);
        Assert.Contains("boundary=", captured.ContentTypeHeader);
        Assert.True(captured.BodyBytes is { Length: > 0 });

        var bodyText = Encoding.UTF8.GetString(captured.BodyBytes!);
        Assert.Matches("name=\"?file\"?", bodyText);
        Assert.Matches("filename\\*?=\"?a\\.txt\"?", bodyText);
        Assert.True(bodyText.Contains("Content-Type: text/plain", StringComparison.OrdinalIgnoreCase));
        Assert.True(IndexOfBytes(captured.BodyBytes!, fileBytes) >= 0);
    }

    [Fact]
    public async Task MultipartStringPart_IncludesNameAndValue()
    {
        var parts = new List<ApiRequestPartDto> { new("title", Value: "hello") };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("multipart/form-data", result.Data!.ContentType);
        Assert.True(result.Data.HasBody);
        var bodyText = Encoding.UTF8.GetString(handler.LastRequest!.BodyBytes!);
        Assert.Matches("name=\"?title\"?", bodyText);
        Assert.Contains("hello", bodyText);
    }

    [Fact]
    public async Task FormUrlEncoded_BuildsNameValueFieldsAndIgnoresFileParts()
    {
        var fileBytes = Encoding.UTF8.GetBytes("file-content");
        var parts = new List<ApiRequestPartDto>
        {
            new("a", Value: "1"),
            new("b", Value: "2"),
            new("doc", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: Convert.ToBase64String(fileBytes))
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/form", null, null, null, null, dryRun: false,
            bodyContentType: "application/x-www-form-urlencoded",
            parts: parts, ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("application/x-www-form-urlencoded", result.Data!.ContentType);
        Assert.True(result.Data.HasBody);
        var captured = handler.LastRequest!;
        Assert.Equal("application/x-www-form-urlencoded", captured.ContentMediaType);
        Assert.Equal("a=1&b=2", Encoding.UTF8.GetString(captured.BodyBytes!));
    }

    [Fact]
    public async Task JsonBody_DefaultsToApplicationJson()
    {
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/items", "{\"x\":1}", null, null, null, dryRun: false,
            ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("application/json", result.Data!.ContentType);
        Assert.True(result.Data.HasBody);
        var captured = handler.LastRequest!;
        Assert.Equal("application/json", captured.ContentMediaType);
        Assert.Equal("{\"x\":1}", Encoding.UTF8.GetString(captured.BodyBytes!));
    }

    [Fact]
    public async Task EmptyPartsWithBody_StillUsesJsonBodyPath()
    {
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/items", "{\"x\":1}", null, null, null, dryRun: false,
            parts: Array.Empty<ApiRequestPartDto>(), ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("application/json", result.Data!.ContentType);
        Assert.Equal("application/json", handler.LastRequest!.ContentMediaType);
        Assert.Equal("{\"x\":1}", Encoding.UTF8.GetString(handler.LastRequest.BodyBytes!));
    }

    [Fact]
    public async Task BlankBodyContentType_DefaultsToJsonBodyPath()
    {
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/items", "{\"x\":1}", null, null, null, dryRun: false,
            bodyContentType: "  ", ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("application/json", result.Data!.ContentType);
        Assert.Equal("application/json", handler.LastRequest!.ContentMediaType);
    }

    [Fact]
    public async Task ExplicitBodyContentType_IsUsedForStringBody()
    {
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/form", "a=1", null, null, null, dryRun: false,
            bodyContentType: "application/x-www-form-urlencoded",
            ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("application/x-www-form-urlencoded", result.Data!.ContentType);
        var captured = handler.LastRequest!;
        Assert.Equal("application/x-www-form-urlencoded", captured.ContentMediaType);
        Assert.Equal("a=1", Encoding.UTF8.GetString(captured.BodyBytes!));
    }

    [Fact]
    public async Task Get_NeverSendsBody_AndReportsNoBodyMetadata()
    {
        var parts = new List<ApiRequestPartDto> { new("a", Value: "1") };
        var (sut, handler) = BuildSut();

        var executed = await sut.ExecuteApi(
            "GET", "/api/items", "{\"x\":1}", null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.Null(executed.Error);
        Assert.False(executed.Data!.HasBody);
        Assert.Null(executed.Data.ContentType);
        Assert.Null(handler.LastRequest!.BodyBytes);
        Assert.Null(handler.LastRequest.ContentMediaType);

        var preview = await sut.ExecuteApi(
            "GET", "/api/items", "{\"x\":1}", null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);

        Assert.Null(preview.Error);
        Assert.False(preview.Data!.HasBody);
        Assert.Null(preview.Data.ContentType);
        Assert.Equal(1, handler.InvocationCount);
    }

    [Fact]
    public async Task Preview_ResolvesRequestBodyMetadataWithoutBoundary()
    {
        var (sut, handler) = BuildSut();
        var parts = new List<ApiRequestPartDto> { new("a", Value: "1") };

        var multipart = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);
        Assert.Null(multipart.Error);
        Assert.Equal("multipart/form-data", multipart.Data!.ContentType);
        Assert.True(multipart.Data.HasBody);

        var form = await sut.ExecuteApi(
            "POST", "/api/form", null, null, null, null, dryRun: true,
            bodyContentType: "application/x-www-form-urlencoded",
            parts: parts, ct: CancellationToken.None);
        Assert.Null(form.Error);
        Assert.Equal("application/x-www-form-urlencoded", form.Data!.ContentType);
        Assert.True(form.Data.HasBody);

        var json = await sut.ExecuteApi(
            "POST", "/api/items", "{}", null, null, null, dryRun: true,
            ct: CancellationToken.None);
        Assert.Null(json.Error);
        Assert.Equal("application/json", json.Data!.ContentType);
        Assert.True(json.Data.HasBody);

        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task InvalidBase64Part_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new("file", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: "not-base64")
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_filter", result.Error!.Code);
        Assert.Equal("medium", result.Confidence);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task BlankPartName_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto> { new(" ", Value: "x") };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_filter", result.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task MalformedBodyContentType_ReturnsInvalidFilterWithoutDispatch()
    {
        var (sut, handler) = BuildSut();

        var dispatch = await sut.ExecuteApi(
            "POST", "/api/form", "a=1", null, null, null, dryRun: false,
            bodyContentType: "not a media type", ct: CancellationToken.None);
        Assert.NotNull(dispatch.Error);
        Assert.Equal("invalid_filter", dispatch.Error!.Code);

        var preview = await sut.ExecuteApi(
            "POST", "/api/form", "a=1", null, null, null, dryRun: true,
            bodyContentType: "not a media type", ct: CancellationToken.None);
        Assert.NotNull(preview.Error);
        Assert.Equal("invalid_filter", preview.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task Preview_InvalidPart_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new("file", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: "not-base64")
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_filter", result.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    public async Task MultipartMutation_RequiresConfirmedTestDatabase(string method)
    {
        var parts = new List<ApiRequestPartDto> { new("a", Value: "1") };
        var (sut, handler) = BuildSut(testDatabaseConfirmed: false);

        var result = await sut.ExecuteApi(
            method, "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("test_database_not_confirmed", result.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task DeleteWithParts_RejectedBeforeValidationAndDispatch()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new(" ", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: "not-base64")
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "DELETE", "/api/items/1", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("forbidden_by_policy", result.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task UnconfiguredBaseUrl_WithParts_ReturnsSourceUnavailable()
    {
        var parts = new List<ApiRequestPartDto> { new("a", Value: "1") };
        var (sut, handler) = BuildSut(executionBaseUrl: string.Empty);

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("source_unavailable", result.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task NullPartElement_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto> { null! };
        var (sut, handler) = BuildSut();

        var dispatch = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(dispatch.Error);
        Assert.Equal("invalid_filter", dispatch.Error!.Code);
        Assert.Equal("medium", dispatch.Confidence);

        var preview = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(preview.Error);
        Assert.Equal("invalid_filter", preview.Error!.Code);
        Assert.Equal("medium", preview.Confidence);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Theory]
    [InlineData("name-quote")]
    [InlineData("name-newline")]
    [InlineData("file-name-quote")]
    [InlineData("invalid-file-content-type")]
    public async Task PartMetadataWithHeaderUnsafeCharacters_ReturnsInvalidFilterWithoutDispatch(string caseName)
    {
        var part = caseName switch
        {
            "name-quote" => new ApiRequestPartDto("a\"b", Value: "x"),
            "name-newline" => new ApiRequestPartDto("a\nb", Value: "x"),
            "file-name-quote" => new ApiRequestPartDto(
                "file",
                FileName: "a\"b.txt",
                FileContentType: "text/plain",
                ContentBase64: Convert.ToBase64String([1, 2])),
            "invalid-file-content-type" => new ApiRequestPartDto(
                "file",
                FileName: "a.txt",
                FileContentType: "not a media type"),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName))
        };
        var parts = new List<ApiRequestPartDto> { part };
        var (sut, handler) = BuildSut();

        var dispatch = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(dispatch.Error);
        Assert.Equal("invalid_filter", dispatch.Error!.Code);
        Assert.Equal("medium", dispatch.Confidence);

        var preview = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(preview.Error);
        Assert.Equal("invalid_filter", preview.Error!.Code);
        Assert.Equal("medium", preview.Confidence);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task TooManyParts_ReturnsInvalidFilterWithoutDispatch()
    {
        var tooMany = Enumerable.Range(0, 101)
            .Select(i => new ApiRequestPartDto($"p{i}", Value: "v"))
            .ToList();
        var (sut, handler) = BuildSut();

        var rejected = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: tooMany, ct: CancellationToken.None);
        Assert.NotNull(rejected.Error);
        Assert.Equal("invalid_filter", rejected.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);

        var hundred = tooMany.Take(100).ToList();
        var accepted = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: hundred, ct: CancellationToken.None);
        Assert.Null(accepted.Error);
        Assert.Equal(1, handler.InvocationCount);
    }

    [Fact]
    public async Task OversizedPartContent_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new("big", Value: new string('x', 1_048_577))
        };
        var (sut, handler) = BuildSut();

        var dispatch = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(dispatch.Error);
        Assert.Equal("invalid_filter", dispatch.Error!.Code);
        Assert.Equal("medium", dispatch.Confidence);

        var preview = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: true,
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(preview.Error);
        Assert.Equal("invalid_filter", preview.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task MultipartTextFilePart_WithoutBase64_CarriesFileNameAndContentType()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new("file", Value: "hello", FileName: "a.txt", FileContentType: "text/plain")
        };
        var (sut, handler) = BuildSut();

        var result = await sut.ExecuteApi(
            "POST", "/api/upload", null, null, null, null, dryRun: false,
            parts: parts, ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("multipart/form-data", result.Data!.ContentType);
        Assert.True(result.Data.HasBody);
        var captured = handler.LastRequest!;
        Assert.Equal("multipart/form-data", captured.ContentMediaType);
        Assert.Contains("boundary=", captured.ContentTypeHeader);
        var bodyText = Encoding.UTF8.GetString(captured.BodyBytes!);
        Assert.Matches("name=\"?file\"?", bodyText);
        Assert.Matches("filename\\*?=\"?a\\.txt\"?", bodyText);
        Assert.True(bodyText.Contains("Content-Type: text/plain", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("hello", bodyText);
    }

    [Fact]
    public async Task FormUrlEncoded_WithOnlyFileParts_ReturnsInvalidFilterWithoutDispatch()
    {
        var parts = new List<ApiRequestPartDto>
        {
            new("doc", FileName: "a.txt", FileContentType: "text/plain", ContentBase64: Convert.ToBase64String([1, 2, 3]))
        };
        var (sut, handler) = BuildSut();

        var dispatch = await sut.ExecuteApi(
            "POST", "/api/form", null, null, null, null, dryRun: false,
            bodyContentType: "application/x-www-form-urlencoded",
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(dispatch.Error);
        Assert.Equal("invalid_filter", dispatch.Error!.Code);

        var preview = await sut.ExecuteApi(
            "POST", "/api/form", null, null, null, null, dryRun: true,
            bodyContentType: "application/x-www-form-urlencoded",
            parts: parts, ct: CancellationToken.None);
        Assert.NotNull(preview.Error);
        Assert.Equal("invalid_filter", preview.Error!.Code);
        Assert.Equal(0, handler.InvocationCount);
    }

    [Fact]
    public async Task BodyContentTypeWithParameters_IsAcceptedAndForwarded()
    {
        var (sut, handler) = BuildSut();

        var json = await sut.ExecuteApi(
            "POST", "/api/items", "{\"x\":1}", null, null, null, dryRun: false,
            bodyContentType: "application/json; charset=utf-8",
            ct: CancellationToken.None);
        Assert.Null(json.Error);
        Assert.Equal("application/json; charset=utf-8", json.Data!.ContentType);
        Assert.True(json.Data.HasBody);
        var capturedJson = handler.LastRequest!;
        Assert.Equal("application/json", capturedJson.ContentMediaType);
        Assert.True(capturedJson.ContentTypeHeader!.Contains("charset=utf-8", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("{\"x\":1}", Encoding.UTF8.GetString(capturedJson.BodyBytes!));

        var parts = new List<ApiRequestPartDto> { new("a", Value: "1") };
        var form = await sut.ExecuteApi(
            "POST", "/api/form", null, null, null, null, dryRun: false,
            bodyContentType: "application/x-www-form-urlencoded; charset=utf-8",
            parts: parts, ct: CancellationToken.None);
        Assert.Null(form.Error);
        Assert.Equal("application/x-www-form-urlencoded", form.Data!.ContentType);
        var capturedForm = handler.LastRequest!;
        Assert.Equal("application/x-www-form-urlencoded", capturedForm.ContentMediaType);
        Assert.Equal("a=1", Encoding.UTF8.GetString(capturedForm.BodyBytes!));
    }

    private static (TestingCapabilities Sut, CapturingHandler Handler) BuildSut(
        CapturingHandler? handler = null,
        string? outputDirectory = null,
        bool testDatabaseConfirmed = true,
        int responseMaxBytes = 1024,
        string? executionBaseUrl = "https://test.local")
    {
        handler ??= new CapturingHandler();
        var targetAppOptions = Options.Create(new TargetAppOptions
        {
            ExecutionBaseUrl = executionBaseUrl ?? string.Empty
        });
        var sut = new TestingCapabilities(
            new StubHttpClientFactory(handler),
            targetAppOptions,
            Options.Create(new McpServerOptions
            {
                ResponseMaxBytes = responseMaxBytes,
                ResponseOutputDirectory = outputDirectory ?? string.Empty
            }),
            Options.Create(new SqlOptions { TestDatabaseConfirmed = testDatabaseConfirmed }),
            new SnapshotParser(targetAppOptions),
            new AuditLogger(NullLogger<AuditLogger>.Instance),
            new RequestAuth(Options.Create(new RequestAuthOptions())));
        return (sut, handler);
    }

    private static int IndexOfBytes(byte[] source, byte[] pattern)
    {
        if (pattern.Length == 0 || source.Length < pattern.Length)
            return -1;
        for (var i = 0; i <= source.Length - pattern.Length; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++)
            {
                if (source[i + j] != pattern[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return i;
        }

        return -1;
    }

    private sealed record CapturedRequest(
        string Method,
        string? ContentMediaType,
        string? ContentTypeHeader,
        byte[]? BodyBytes);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public int InvocationCount { get; private set; }

        public CapturedRequest? LastRequest { get; private set; }

        public Func<HttpResponseMessage>? ResponseFactory { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            InvocationCount++;
            byte[]? bodyBytes = null;
            if (request.Content is not null)
                bodyBytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            LastRequest = new CapturedRequest(
                request.Method.Method,
                request.Content?.Headers.ContentType?.MediaType,
                request.Content?.Headers.ContentType?.ToString(),
                bodyBytes);
            return ResponseFactory?.Invoke()
                ?? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json")
                };
        }
    }

    private sealed class StubHttpClientFactory(CapturingHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
