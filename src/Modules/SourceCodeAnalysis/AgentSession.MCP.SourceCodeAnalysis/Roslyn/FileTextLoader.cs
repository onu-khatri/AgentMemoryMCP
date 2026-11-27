using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Lazily reads a source file the first time a document's text or syntax tree is requested.
/// Replaces the previous eager <c>File.ReadAllText</c> + <c>SourceText.From</c> per file so that
/// building the solution does not read every source file up front (Tier-0/overview paths never pay it).
/// </summary>
internal sealed class FileTextLoader(string filePath) : TextLoader
{
    public override Task<TextAndVersion> LoadTextAndVersionAsync(
        LoadTextOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = SourceText.From(File.ReadAllText(filePath), Encoding.UTF8);
        return Task.FromResult(TextAndVersion.Create(text, VersionStamp.Create(), filePath));
    }
}