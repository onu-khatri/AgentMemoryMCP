using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Ef;

public sealed class MigrationScanner(IOptions<TargetAppOptions> options) : IMigrationScanner
{
    private readonly TargetAppOptions _options = options.Value;

    public IReadOnlyList<MigrationInfo> Scan()
    {
        var migrationsPath = Path.Combine(_options.SolutionRoot, _options.MigrationsPath);
        if (!Directory.Exists(migrationsPath))
        {
            return [];
        }

        var result = new List<MigrationInfo>();
        foreach (var file in Directory.EnumerateFiles(migrationsPath, "*.cs", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.EndsWith(".Designer", StringComparison.Ordinal) ||
                name.EndsWith("ModelSnapshot", StringComparison.Ordinal))
            {
                continue;
            }

            var designerPath = Path.Combine(migrationsPath, name + ".Designer.cs");
            var designerExists = File.Exists(designerPath);
            var id = ExtractMigrationId(designerExists ? designerPath : file);
            if (id is null)
            {
                continue;
            }

            var dbContext = ExtractDbContext(designerExists ? designerPath : file);

            result.Add(new MigrationInfo(id, id, designerExists, dbContext));
        }

        return result.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
    }

    private static string? ExtractMigrationId(string file)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
        var root = tree.GetRoot();
        var attribute = root.DescendantNodes()
            .OfType<AttributeSyntax>()
            .FirstOrDefault(a => a.Name.ToString() == "Migration");
        var arg = attribute?.ArgumentList?.Arguments.FirstOrDefault()?.Expression as LiteralExpressionSyntax;
        return arg?.Token.ValueText;
    }

    private static string? ExtractDbContext(string file)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
        var root = tree.GetRoot();
        var attribute = root.DescendantNodes()
            .OfType<AttributeSyntax>()
            .FirstOrDefault(a => a.Name.ToString() == "DbContext");
        return attribute?.ArgumentList?.Arguments.FirstOrDefault()?.ToString();
    }
}