using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.Core.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class SchemaComparerTests
{
    private readonly SchemaComparer _sut = new();

    [Fact]
    public void Compare_RepresentationAliases_AreInfoNotReview()
    {
        var left = Table(
            ("Id", "int"), ("Flag", "bit"), ("Version", "rowversion"),
            ("Created", "datetime2(3)"), ("Code", "nvarchar(50)"), ("Amount", "decimal(18,2)"));
        var right = Table(
            ("Id", "int(4)"), ("Flag", "bit(1)"), ("Version", "timestamp(8)"),
            ("Created", "datetime2(7)"), ("Code", "nvarchar(100)"), ("Amount", "decimal(9)"));

        var differences = _sut.Compare([left], [right], "snapshot", "live");

        Assert.Contains(differences, d => d.Object.EndsWith("Id") && d.Severity == "info");
        Assert.Contains(differences, d => d.Object.EndsWith("Flag") && d.Severity == "info");
        Assert.Contains(differences, d => d.Object.EndsWith("Version") && d.Severity == "info");
        Assert.Contains(differences, d => d.Object.EndsWith("Created") && d.Severity == "review");
        Assert.Contains(differences, d => d.Object.EndsWith("Code") && d.Severity == "review");
        Assert.Contains(differences, d => d.Object.EndsWith("Amount") && d.Severity == "review");
        Assert.DoesNotContain(differences, d => d.Object.EndsWith("Id") && d.Severity == "review");
    }

    [Fact]
    public void Compare_MissingAndExtraTables_AreReported()
    {
        var left = TableWithName("LeftOnly", ("Id", "int"));
        var right = TableWithName("RightOnly", ("Id", "int"));

        var differences = _sut.Compare([left], [right], "snapshot", "live");

        Assert.Contains(differences, d => d.Kind == "missing_table" && d.Object == "dbo.LeftOnly");
        Assert.Contains(differences, d => d.Kind == "extra_table" && d.Object == "dbo.RightOnly");
    }

    [Fact]
    public void Compare_MissingColumn_IsReported()
    {
        var left = Table(("Id", "int"), ("Extra", "int"));
        var right = Table(("Id", "int"));

        var differences = _sut.Compare([left], [right], "snapshot", "live");

        Assert.Contains(differences, d => d.Kind == "missing_column" && d.Object == "dbo.B_Loan.Extra");
    }

    [Fact]
    public void Compare_NullabilityDifference_IsReview()
    {
        var left = Table(("Id", "int"));
        var right = Table(("Id", "int")) with
        {
            Columns =
            [
                new ColumnDto("Id", ["Id"], "object", "int", true, null, null, null, null, null, "none", false)
            ]
        };

        var differences = _sut.Compare([left], [right], "snapshot", "live");

        Assert.Contains(differences, d => d.Kind == "nullability_mismatch" && d.Object == "dbo.B_Loan.Id");
    }

    private static RelationalTableDto Table(params (string Name, string Type)[] columns) =>
        TableWithName("B_Loan", columns);

    private static RelationalTableDto TableWithName(string name, params (string Name, string Type)[] columns) =>
        new("dbo", name, "table", ["Sample.Entity"],
            columns.Select(c => new ColumnDto(c.Name, [c.Name], "object", c.Type, false, null, null, null, null, null, "none", false)).ToList(),
            new PrimaryKeyDto(["Id"]), [], []);
}
