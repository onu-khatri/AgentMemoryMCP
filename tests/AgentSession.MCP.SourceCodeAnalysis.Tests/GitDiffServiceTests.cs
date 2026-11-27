using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class GitDiffServiceTests
{
    // ---- Positive (ParseDiff, pure unit test — no git invocation) ----

    [Fact]
    public void ParseDiff_ReturnsChangedFileAndLines()
    {
        const string diff = """
            diff --git a/Sample.cs b/Sample.cs
            index 123..456 100644
            --- a/Sample.cs
            +++ b/Sample.cs
            @@ -1,1 +1,2 @@
             public class Sample { }
            +public class Extra { }
            """;

        var files = GitDiffService.ParseDiff(diff);

        Assert.NotEmpty(files);
        var file = files.Single();
        Assert.Equal("Sample.cs", file.Path);
        Assert.Contains(1, file.ChangedLines);
        Assert.Contains(2, file.ChangedLines);
    }

    [Fact]
    public void ParseDiff_MultipleFiles_ReturnsEach()
    {
        const string diff = """
            diff --git a/A.cs b/A.cs
            --- a/A.cs
            +++ b/A.cs
            @@ -1 +1 @@
            -old
            +new
            diff --git a/B.cs b/B.cs
            --- a/B.cs
            +++ b/B.cs
            @@ -1 +1 @@
            -old
            +new
            """;

        var files = GitDiffService.ParseDiff(diff);

        Assert.Equal(2, files.Count);
        Assert.Contains(files, f => f.Path == "A.cs");
        Assert.Contains(files, f => f.Path == "B.cs");
    }

    [Fact]
    public void ParseDiff_EmptyDiff_ReturnsEmpty()
    {
        var files = GitDiffService.ParseDiff(string.Empty);

        Assert.Empty(files);
    }

    [Fact]
    public void ParseDiff_AddedFile_ReturnsChangedLines()
    {
        const string diff = """
            diff --git a/New.cs b/New.cs
            new file mode 100644
            --- /dev/null
            +++ b/New.cs
            @@ -0,0 +1,3 @@
            +line1
            +line2
            +line3
            """;

        var files = GitDiffService.ParseDiff(diff);

        Assert.NotEmpty(files);
        var file = files.Single();
        Assert.Equal("New.cs", file.Path);
        Assert.Equal(3, file.ChangedLines.Count);
    }

    // ---- Negative (no git invocation) ----

    [Fact]
    public async Task GetChangedFiles_NotGitRepo_ReturnsEmpty()
    {
        var sut = new GitDiffService(Options.Create(new TargetAppOptions { SolutionRoot = "C:/nonexistent/path" }));

        var files = await sut.GetChangedFilesAsync(null, CancellationToken.None);

        Assert.Empty(files);
    }

    [Fact]
    public async Task GetChangedFiles_EmptySolutionRoot_ReturnsEmpty()
    {
        var sut = new GitDiffService(Options.Create(new TargetAppOptions { SolutionRoot = string.Empty }));

        var files = await sut.GetChangedFilesAsync(null, CancellationToken.None);

        Assert.Empty(files);
    }
}