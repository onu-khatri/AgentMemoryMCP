using AgentSession.MCP.DatabaseQuery.Sql;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class SqlCatalogTypeFormattingTests
{
    [Theory]
    [InlineData("int", 4, 10, 0, "int")]
    [InlineData("bit", 1, 1, 0, "bit")]
    [InlineData("timestamp", 8, 0, 0, "rowversion")]
    [InlineData("nvarchar", 100, 0, 0, "nvarchar(50)")]
    [InlineData("nvarchar", -1, 0, 0, "nvarchar(max)")]
    [InlineData("decimal", 9, 18, 2, "decimal(18,2)")]
    [InlineData("datetime2", 8, 27, 3, "datetime2(3)")]
    public void FormatStoreType_ProducesCanonicalSqlType(
        string typeName, short maxLength, byte precision, byte scale, string expected)
    {
        Assert.Equal(expected, SqlCatalogReader.FormatStoreType(typeName, maxLength, precision, scale));
    }
}
