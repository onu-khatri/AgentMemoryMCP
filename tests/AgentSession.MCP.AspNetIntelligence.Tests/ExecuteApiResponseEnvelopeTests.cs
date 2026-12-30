using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AgentSession.MCP.AspNetIntelligence.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.DatabaseQuery.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class ExecuteApiResponseEnvelopeTests
{
    [Fact]
    public async Task JsonResponse_ReturnsInlineBodyAndWritesNoFile()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var handler = new ScriptedHandler { ResponseFactory = () => JsonOk("{\"a\":1}") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/items", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("json", result.Data!.ResponseKind);
            Assert.Equal("{\"a\":1}", result.Data.Body);
            Assert.Null(result.Data.ResponseFiles);
            Assert.Null(result.Data.ResponseParts);
            Assert.Null(result.Data.ResponseBodyBase64);
            Assert.StartsWith("application/json", result.Data.ResponseContentType);
            Assert.False(Directory.Exists(outputDirectory));
            Assert.Equal(1, handler.InvocationCount);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task TextResponse_ReturnsInlineBody()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var handler = new ScriptedHandler { ResponseFactory = () => TextOk("hello", "text/plain") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/text", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("text", result.Data!.ResponseKind);
            Assert.Equal("hello", result.Data.Body);
            Assert.Null(result.Data.ResponseFiles);
            Assert.StartsWith("text/plain", result.Data.ResponseContentType);
            Assert.False(Directory.Exists(outputDirectory));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task DataResponse_WritesFileWithBinExtension()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = new byte[] { 1, 2, 3, 4 };
            var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk(bytes, "application/octet-stream") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/binary", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("data", result.Data!.ResponseKind);
            Assert.Null(result.Data.Body);
            Assert.Equal("application/octet-stream", result.Data.ResponseContentType);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.True(Path.IsPathRooted(file.Path));
            Assert.StartsWith(Path.GetFullPath(outputDirectory), file.Path);
            Assert.EndsWith(".bin", file.Path);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
            Assert.Equal(bytes.Length, file.SizeBytes);
            Assert.Equal("application/octet-stream", file.ContentType);
            Assert.Null(file.FileName);
            Assert.NotNull(file.Headers);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task FileAttachmentResponse_UsesDispositionFileNameAndPdfExtension()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("%PDF-1.4 sample");
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => BinaryOk(bytes, "application/pdf", "attachment; filename=\"report.pdf\"")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/report", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("files", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal("report.pdf", file.FileName);
            Assert.EndsWith(".pdf", file.Path);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
            Assert.Equal(bytes.Length, file.SizeBytes);
            Assert.Equal("application/pdf", file.ContentType);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MultipartResponse_ParsesTextAndBinaryParts()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            const string boundary = "test-boundary-123";
            var binaryBytes = new byte[] { 0x00, 0x01, 0xFF, 0x10 };
            var body = BuildMultipartBody(boundary, binaryBytes);
            var handler = new ScriptedHandler { ResponseFactory = () => MultipartOk(boundary, body) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("multipart", result.Data!.ResponseKind);
            Assert.Null(result.Data.Body);
            Assert.Null(result.Data.ResponseFiles);
            Assert.StartsWith("multipart/form-data", result.Data.ResponseContentType);
            var parts = result.Data.ResponseParts!;
            Assert.Equal(2, parts.Count);

            var textPart = parts[0];
            Assert.Equal("meta", textPart.Name);
            Assert.Equal("text", textPart.Content);
            Assert.Null(textPart.FilePath);
            Assert.Equal("text/plain", textPart.ContentType);
            Assert.Equal(4, textPart.SizeBytes);
            Assert.Null(textPart.ContentBase64);
            Assert.NotNull(textPart.Headers);
            Assert.True(textPart.Headers!.ContainsKey("Content-Disposition"));

            var binaryPart = parts[1];
            Assert.Equal("blob", binaryPart.Name);
            Assert.Equal("data.bin", binaryPart.FileName);
            Assert.Null(binaryPart.Content);
            Assert.NotNull(binaryPart.FilePath);
            Assert.True(File.Exists(binaryPart.FilePath));
            Assert.Equal(binaryBytes, File.ReadAllBytes(binaryPart.FilePath!));
            Assert.Equal(binaryBytes.Length, binaryPart.SizeBytes);
            Assert.Equal("application/octet-stream", binaryPart.ContentType);
            Assert.Null(binaryPart.ContentBase64);
            Assert.EndsWith(".bin", binaryPart.FilePath);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task EventStreamResponse_WritesTxtFile()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var payload = "data: hello\n\n";
            var handler = new ScriptedHandler { ResponseFactory = () => TextOk(payload, "text/event-stream") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/events", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("stream", result.Data!.ResponseKind);
            Assert.Null(result.Data.Body);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.EndsWith(".txt", file.Path);
            Assert.Equal(payload, File.ReadAllText(file.Path));
            Assert.Equal(Encoding.UTF8.GetByteCount(payload), file.SizeBytes);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task ChunkedResponseWithoutLength_IsClassifiedAsStream()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("chunked-stream-body");
            var handler = new ScriptedHandler { ResponseFactory = () => ChunkedOk(bytes) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/chunked", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("stream", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.True(File.Exists(file.Path));
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Theory]
    [InlineData("data")]
    [InlineData("files")]
    [InlineData("stream")]
    [InlineData("multipart")]
    public async Task UnsetOutputDirectory_ForFileKinds_ReturnsNotConfigured(string kind)
    {
        var handler = new ScriptedHandler { ResponseFactory = () => ResponseForKind(kind) };
        var sut = BuildSut(handler, outputDirectory: string.Empty);

        var result = await sut.ExecuteApi(
            "GET", "/api/items", null, null, null, null, dryRun: false,
            ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("not_configured", result.Error!.Code);
        Assert.Null(result.Data);
        Assert.Equal("low", result.Confidence);
        Assert.Equal("api-testing", result.Source);
        Assert.Equal(1, handler.InvocationCount);
    }

    [Fact]
    public async Task UnsetOutputDirectory_JsonAndTextStillSucceedInline()
    {
        var handler = new ScriptedHandler { ResponseFactory = () => JsonOk("{\"ok\":true}") };
        var sut = BuildSut(handler, outputDirectory: string.Empty);

        var jsonResult = await sut.ExecuteApi(
            "GET", "/api/json", null, null, null, null, dryRun: false,
            ct: CancellationToken.None);
        Assert.Null(jsonResult.Error);
        Assert.Equal("json", jsonResult.Data!.ResponseKind);
        Assert.Equal("{\"ok\":true}", jsonResult.Data.Body);

        handler.ResponseFactory = () => TextOk("plain", "text/plain");
        var textResult = await sut.ExecuteApi(
            "GET", "/api/text", null, null, null, null, dryRun: false,
            ct: CancellationToken.None);
        Assert.Null(textResult.Error);
        Assert.Equal("text", textResult.Data!.ResponseKind);
        Assert.Equal("plain", textResult.Data.Body);
    }

    [Fact]
    public async Task LargeResponse_IsTruncatedAndWrittenBytesAreBounded()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
            var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk(bytes, "application/octet-stream") };
            var sut = BuildSut(handler, outputDirectory, responseMaxBytes: 4);

            var result = await sut.ExecuteApi(
                "GET", "/api/binary", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.True(result.Data!.Truncated);
            var file = Assert.Single(result.Data.ResponseFiles!);
            var written = File.ReadAllBytes(file.Path);
            Assert.Equal(4, written.Length);
            Assert.Equal(bytes[..4], written);
            Assert.Equal(4, file.SizeBytes);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task ResponseAtCap_IsNotTruncated()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = new byte[] { 1, 2, 3, 4 };
            var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk(bytes, "application/octet-stream") };
            var sut = BuildSut(handler, outputDirectory, responseMaxBytes: 4);

            var result = await sut.ExecuteApi(
                "GET", "/api/binary", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.False(result.Data!.Truncated);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task ZeroByteResponses_ReturnInlineEmptyBodyWithoutFile()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk([], "application/json", status: HttpStatusCode.NoContent) };
            var sut = BuildSut(handler, outputDirectory);

            var jsonResult = await sut.ExecuteApi(
                "GET", "/api/empty", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);
            Assert.Null(jsonResult.Error);
            Assert.Equal("json", jsonResult.Data!.ResponseKind);
            Assert.Equal(string.Empty, jsonResult.Data.Body);
            Assert.Null(jsonResult.Data.ResponseFiles);
            Assert.False(Directory.Exists(outputDirectory));

            handler.ResponseFactory = () => BinaryOk([], "text/plain");
            var textResult = await sut.ExecuteApi(
                "GET", "/api/empty-text", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);
            Assert.Null(textResult.Error);
            Assert.Equal("text", textResult.Data!.ResponseKind);
            Assert.Equal(string.Empty, textResult.Data.Body);
            Assert.Null(textResult.Data.ResponseFiles);
            Assert.False(Directory.Exists(outputDirectory));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MalformedMultipartWithoutBoundary_FallsBackToDataFile()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            const string raw = "raw-multipart-bytes";
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => BinaryOk(Encoding.UTF8.GetBytes(raw), "multipart/form-data")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("data", result.Data!.ResponseKind);
            Assert.Null(result.Data.ResponseParts);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal(raw, File.ReadAllText(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task AttachmentFileNameWithPathTraversal_IsSanitizedInsideOutputDirectory()
    {
        var root = CreateTempPath();
        var outputDirectory = Path.Combine(root, "a", "b", "responses");
        Directory.CreateDirectory(outputDirectory);
        var escapedPath = Path.GetFullPath(Path.Combine(outputDirectory, "../../evil.txt"));
        try
        {
            var bytes = Encoding.UTF8.GetBytes("payload");
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => BinaryOk(bytes, "application/octet-stream", "attachment; filename=\"../../evil.txt\"")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/file", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("files", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            var fullOutput = Path.GetFullPath(outputDirectory);
            Assert.StartsWith(fullOutput, Path.GetFullPath(file.Path));
            Assert.EndsWith("evil.txt", file.Path);
            Assert.True(File.Exists(file.Path));
            Assert.False(File.Exists(escapedPath));
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(root);
            if (File.Exists(escapedPath))
                File.Delete(escapedPath);
        }
    }

    [Fact]
    public async Task UnwritableOutputDirectory_ReturnsNotConfiguredWithMessage()
    {
        var root = CreateTempPath();
        Directory.CreateDirectory(root);
        var blockedPath = Path.Combine(root, "not-a-directory");
        File.WriteAllText(blockedPath, "keep");
        try
        {
            var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk([1, 2, 3], "application/octet-stream") };
            var sut = BuildSut(handler, blockedPath);

            var result = await sut.ExecuteApi(
                "GET", "/api/binary", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.NotNull(result.Error);
            Assert.Equal("not_configured", result.Error!.Code);
            Assert.Null(result.Data);
            Assert.Equal("low", result.Confidence);
            Assert.Contains("unusable", result.Error.Message);
            Assert.Contains("dispatched", result.Error.Message);
            Assert.Contains("200", result.Error.Message);
            Assert.Equal("keep", File.ReadAllText(blockedPath));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ChunkedJson_IsClassifiedJsonInline()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("{\"chunked\":true}");
            var handler = new ScriptedHandler { ResponseFactory = () => ChunkedOk(bytes, "application/json") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/json", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("json", result.Data!.ResponseKind);
            Assert.Equal("{\"chunked\":true}", result.Data.Body);
            Assert.Null(result.Data.ResponseFiles);
            Assert.False(Directory.Exists(outputDirectory));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task ChunkedText_IsClassifiedTextInline()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("chunked text");
            var handler = new ScriptedHandler { ResponseFactory = () => ChunkedOk(bytes, "text/plain") };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/text", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("text", result.Data!.ResponseKind);
            Assert.Equal("chunked text", result.Data.Body);
            Assert.Null(result.Data.ResponseFiles);
            Assert.False(Directory.Exists(outputDirectory));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task TextAttachment_IsClassifiedFiles()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("a,b\n1,2\n");
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => BinaryOk(bytes, "text/csv", "attachment; filename=\"report.csv\"")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/report", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("files", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal("report.csv", file.FileName);
            Assert.EndsWith(".csv", file.Path);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task ChunkedAttachment_IsClassifiedFiles()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("%PDF-1.4 chunked");
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => ChunkedOk(bytes, "application/pdf", "attachment; filename=\"report.pdf\"")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/report", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("files", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.EndsWith(".pdf", file.Path);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MultipartJsonPart_IsInlineContent()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            const string boundary = "json-part-boundary";
            const string json = "{\"a\":1}";
            var body = BuildMultipartBodyWithParts(
                boundary,
                ("Content-Disposition: form-data; name=\"meta\"\r\nContent-Type: application/json",
                    Encoding.UTF8.GetBytes(json)));
            var handler = new ScriptedHandler { ResponseFactory = () => MultipartOk(boundary, body) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("multipart", result.Data!.ResponseKind);
            var part = Assert.Single(result.Data.ResponseParts!);
            Assert.Equal("meta", part.Name);
            Assert.Equal(json, part.Content);
            Assert.Null(part.FilePath);
            Assert.Equal("application/json", part.ContentType);
            Assert.Equal(Encoding.UTF8.GetByteCount(json), part.SizeBytes);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MultipartTextPart_RespectsCharsetWithUtf8Fallback()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            const string boundary = "charset-boundary";
            var body = BuildMultipartBodyWithParts(
                boundary,
                ("Content-Disposition: form-data; name=\"latin\"\r\nContent-Type: text/plain; charset=iso-8859-1",
                    new byte[] { 0xE9 }),
                ("Content-Disposition: form-data; name=\"unknown\"\r\nContent-Type: text/plain; charset=x-unknown",
                    Encoding.UTF8.GetBytes("ok")));
            var handler = new ScriptedHandler { ResponseFactory = () => MultipartOk(boundary, body) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            var parts = result.Data!.ResponseParts!;
            Assert.Equal("é", parts.Single(part => part.Name == "latin").Content);
            Assert.Equal("ok", parts.Single(part => part.Name == "unknown").Content);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Theory]
    [InlineData("application/json", ".json")]
    [InlineData("application/xml", ".xml")]
    [InlineData("text/csv", ".csv")]
    [InlineData("text/html", ".html")]
    [InlineData("image/gif", ".gif")]
    [InlineData("image/webp", ".webp")]
    public async Task AttachmentWithoutExtension_UsesMappedExtension(string mediaType, string expectedExtension)
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("payload");
            var handler = new ScriptedHandler
            {
                ResponseFactory = () => BinaryOk(bytes, mediaType, "attachment; filename=\"report\"")
            };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/file", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("files", result.Data!.ResponseKind);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal("report", file.FileName);
            Assert.EndsWith(expectedExtension, file.Path);
            Assert.Equal(bytes, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MultipartBoundaryOver70Chars_FallsBackToDataFile()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            var boundary = new string('b', 80);
            var raw = Encoding.UTF8.GetBytes("raw-boundary-bytes");
            var handler = new ScriptedHandler { ResponseFactory = () => MultipartOk(boundary, raw) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("data", result.Data!.ResponseKind);
            Assert.Null(result.Data.ResponseParts);
            var file = Assert.Single(result.Data.ResponseFiles!);
            Assert.Equal(raw, File.ReadAllBytes(file.Path));
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task MultipartBinaryPartBodyContainingDelimiterText_DoesNotSplitPart()
    {
        var outputDirectory = CreateTempPath();
        try
        {
            const string boundary = "split-boundary";
            var delimiterText = Encoding.ASCII.GetBytes($"--{boundary}");
            var binaryBytes = new byte[2 + delimiterText.Length + 2];
            binaryBytes[0] = 0x00;
            binaryBytes[1] = 0x01;
            Buffer.BlockCopy(delimiterText, 0, binaryBytes, 2, delimiterText.Length);
            binaryBytes[^2] = 0x02;
            binaryBytes[^1] = 0x03;
            var body = BuildMultipartBodyWithParts(
                boundary,
                ("Content-Disposition: form-data; name=\"blob\"; filename=\"blob.bin\"\r\nContent-Type: application/octet-stream",
                    binaryBytes));
            var handler = new ScriptedHandler { ResponseFactory = () => MultipartOk(boundary, body) };
            var sut = BuildSut(handler, outputDirectory);

            var result = await sut.ExecuteApi(
                "GET", "/api/multipart", null, null, null, null, dryRun: false,
                ct: CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Equal("multipart", result.Data!.ResponseKind);
            var part = Assert.Single(result.Data.ResponseParts!);
            Assert.NotNull(part.FilePath);
            Assert.True(File.Exists(part.FilePath));
            Assert.Equal(binaryBytes, File.ReadAllBytes(part.FilePath!));
            Assert.Equal(binaryBytes.Length, part.SizeBytes);
        }
        finally
        {
            Cleanup(outputDirectory);
        }
    }

    [Fact]
    public async Task NotConfigured_MessageNamesDispatchedRequestAndStatus()
    {
        var handler = new ScriptedHandler { ResponseFactory = () => BinaryOk([1, 2, 3], "application/octet-stream") };
        var sut = BuildSut(handler, outputDirectory: string.Empty);

        var result = await sut.ExecuteApi(
            "GET", "/api/binary", null, null, null, null, dryRun: false,
            ct: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("not_configured", result.Error!.Code);
        Assert.Equal("low", result.Confidence);
        Assert.Contains("dispatched", result.Error.Message);
        Assert.Contains("200", result.Error.Message);
    }

    private static TestingCapabilities BuildSut(
        ScriptedHandler handler,
        string outputDirectory,
        int responseMaxBytes = 1024,
        bool testDatabaseConfirmed = true)
    {
        var targetAppOptions = Options.Create(new TargetAppOptions { ExecutionBaseUrl = "https://test.local" });
        return new TestingCapabilities(
            new StubHttpClientFactory(handler),
            targetAppOptions,
            Options.Create(new McpServerOptions
            {
                ResponseMaxBytes = responseMaxBytes,
                ResponseOutputDirectory = outputDirectory
            }),
            Options.Create(new SqlOptions { TestDatabaseConfirmed = testDatabaseConfirmed }),
            new SnapshotParser(targetAppOptions),
            new AuditLogger(NullLogger<AuditLogger>.Instance),
            new RequestAuth(Options.Create(new RequestAuthOptions())));
    }

    private static string CreateTempPath() =>
        Path.Combine(Path.GetTempPath(), "aspnet-intel-execute-api-tests", Guid.NewGuid().ToString("N"));

    private static void Cleanup(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
        if (File.Exists(path))
            File.Delete(path);
    }

    private static HttpResponseMessage JsonOk(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage TextOk(string text, string mediaType) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, mediaType) };

    private static HttpResponseMessage BinaryOk(
        byte[] bytes,
        string mediaType,
        string? contentDisposition = null,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        if (contentDisposition is not null)
            content.Headers.TryAddWithoutValidation("Content-Disposition", contentDisposition);
        return new HttpResponseMessage(status) { Content = content };
    }

    private static HttpResponseMessage MultipartOk(string boundary, byte[] body)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={boundary}");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage ChunkedOk(
        byte[] bytes,
        string mediaType = "application/octet-stream",
        string? contentDisposition = null)
    {
        var content = new StreamContent(new MemoryStream(bytes));
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        content.Headers.ContentLength = null;
        if (contentDisposition is not null)
            content.Headers.TryAddWithoutValidation("Content-Disposition", contentDisposition);
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        response.Headers.TransferEncodingChunked = true;
        return response;
    }

    private static byte[] BuildMultipartBodyWithParts(string boundary, params (string Headers, byte[] Body)[] parts)
    {
        using var stream = new MemoryStream();
        var crlf = Encoding.ASCII.GetBytes("\r\n");
        foreach (var (headers, body) in parts)
        {
            var prefix = Encoding.ASCII.GetBytes($"--{boundary}\r\n{headers}\r\n\r\n");
            stream.Write(prefix, 0, prefix.Length);
            stream.Write(body, 0, body.Length);
            stream.Write(crlf, 0, crlf.Length);
        }

        var suffix = Encoding.ASCII.GetBytes($"--{boundary}--\r\n");
        stream.Write(suffix, 0, suffix.Length);
        return stream.ToArray();
    }

    private static HttpResponseMessage ResponseForKind(string kind) => kind switch
    {
        "data" => BinaryOk([1, 2, 3], "application/octet-stream"),
        "files" => BinaryOk(Encoding.UTF8.GetBytes("pdf"), "application/pdf", "attachment; filename=\"report.pdf\""),
        "stream" => TextOk("event", "text/event-stream"),
        "multipart" => MultipartOk("unset-dir-boundary", BuildMultipartBody("unset-dir-boundary", [1, 2, 3])),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static byte[] BuildMultipartBody(string boundary, byte[] binaryBytes)
    {
        var prefix = Encoding.ASCII.GetBytes(
            $"--{boundary}\r\n" +
            "Content-Disposition: form-data; name=\"meta\"\r\n" +
            "Content-Type: text/plain\r\n" +
            "\r\n" +
            "text\r\n" +
            $"--{boundary}\r\n" +
            "Content-Disposition: form-data; name=\"blob\"; filename=\"data.bin\"\r\n" +
            "Content-Type: application/octet-stream\r\n" +
            "\r\n");
        var suffix = Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n");
        var result = new byte[prefix.Length + binaryBytes.Length + suffix.Length];
        Buffer.BlockCopy(prefix, 0, result, 0, prefix.Length);
        Buffer.BlockCopy(binaryBytes, 0, result, prefix.Length, binaryBytes.Length);
        Buffer.BlockCopy(suffix, 0, result, prefix.Length + binaryBytes.Length, suffix.Length);
        return result;
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public int InvocationCount { get; private set; }

        public Func<HttpResponseMessage>? ResponseFactory { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            InvocationCount++;
            return Task.FromResult(ResponseFactory!.Invoke());
        }
    }

    private sealed class StubHttpClientFactory(ScriptedHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
