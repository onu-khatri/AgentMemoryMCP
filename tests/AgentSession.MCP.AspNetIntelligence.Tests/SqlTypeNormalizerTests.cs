using AgentSession.MCP.AspNetIntelligence.Ef;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class SqlTypeNormalizerTests
{
    [Theory]
    [InlineData("int", "int")]
    [InlineData("int(4)", "int")]
    [InlineData("integer", "int")]
    [InlineData("bigint", "bigint")]
    [InlineData("smallint", "smallint")]
    [InlineData("tinyint", "tinyint")]
    [InlineData("bit", "bit")]
    [InlineData("bit(1)", "bit")]
    [InlineData("bool", "bit")]
    [InlineData("boolean", "bit")]
    [InlineData("money", "money")]
    [InlineData("smallmoney", "smallmoney")]
    [InlineData("datetime", "datetime")]
    [InlineData("smalldatetime", "smalldatetime")]
    [InlineData("date", "date")]
    [InlineData("uniqueidentifier", "uniqueidentifier")]
    [InlineData("guid", "uniqueidentifier")]
    [InlineData("xml", "xml")]
    [InlineData("sql_variant", "sql_variant")]
    [InlineData("hierarchyid", "hierarchyid")]
    [InlineData("geography", "geography")]
    [InlineData("geometry", "geometry")]
    [InlineData("json", "json")]
    [InlineData("vector(1536)", "vector(1536)")]
    public void Canonicalize_FixedAndScalarTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("varchar", "varchar(1)")]
    [InlineData("character", "char(1)")]
    [InlineData("character varying", "varchar(1)")]
    [InlineData("varchar(50)", "varchar(50)")]
    [InlineData("varchar(max)", "varchar(max)")]
    [InlineData("varchar(-1)", "varchar(max)")]
    [InlineData("char(10)", "char(10)")]
    [InlineData("nvarchar", "nvarchar(1)")]
    [InlineData("national character varying(50)", "nvarchar(50)")]
    [InlineData("nchar(20)", "nchar(20)")]
    [InlineData("binary", "binary(1)")]
    [InlineData("binary varying(16)", "varbinary(16)")]
    [InlineData("varbinary(8000)", "varbinary(8000)")]
    [InlineData("varbinary(max)", "varbinary(max)")]
    [InlineData("image", "varbinary(max)")]
    [InlineData("text", "varchar(max)")]
    [InlineData("ntext", "nvarchar(max)")]
    [InlineData("sysname", "nvarchar(128)")]
    public void Canonicalize_LengthAndLegacyTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("datetime2", "datetime2(7)")]
    [InlineData("datetime2(3)", "datetime2(3)")]
    [InlineData("datetime2(7)", "datetime2(7)")]
    [InlineData("datetimeoffset", "datetimeoffset(7)")]
    [InlineData("datetimeoffset(3)", "datetimeoffset(3)")]
    [InlineData("time", "time(7)")]
    [InlineData("time(0)", "time(0)")]
    public void Canonicalize_TemporalTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("decimal", "decimal(18,0)")]
    [InlineData("decimal(9)", "decimal(9,0)")]
    [InlineData("decimal(18,2)", "decimal(18,2)")]
    [InlineData("dec(18,2)", "decimal(18,2)")]
    [InlineData("numeric(18,2)", "decimal(18,2)")]
    public void Canonicalize_DecimalTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("float", "float(53)")]
    [InlineData("float(53)", "float(53)")]
    [InlineData("float(24)", "float(24)")]
    [InlineData("real", "float(24)")]
    [InlineData("double precision", "float(53)")]
    public void Canonicalize_FloatTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("timestamp", "rowversion")]
    [InlineData("timestamp(8)", "rowversion")]
    [InlineData("rowversion", "rowversion")]
    public void Canonicalize_RowVersionTypes(string input, string expected)
    {
        Assert.Equal(expected, SqlTypeNormalizer.Canonicalize(input));
    }

    [Theory]
    [InlineData("int", "int(4)", true)]
    [InlineData("bit", "bit(1)", true)]
    [InlineData("rowversion", "timestamp(8)", true)]
    [InlineData("datetime2", "datetime2(7)", true)]
    [InlineData("decimal(18)", "decimal(18,0)", true)]
    [InlineData("numeric(18,2)", "decimal(18,2)", true)]
    [InlineData("real", "float(24)", true)]
    [InlineData("varchar(50)", "varchar(100)", false)]
    [InlineData("datetime2(3)", "datetime2(7)", false)]
    [InlineData("decimal(18,2)", "decimal(18,4)", false)]
    public void AreEquivalent_ReportsRepresentationOnly(
        string left, string right, bool expectedEquivalent)
    {
        var equivalent = SqlTypeNormalizer.AreEquivalent(left, right, out var representationalOnly);

        Assert.Equal(expectedEquivalent, equivalent);
        if (expectedEquivalent)
            Assert.True(representationalOnly);
    }
}
