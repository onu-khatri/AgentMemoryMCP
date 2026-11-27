using AgentSession.MCP.DatabaseQuery.Sql;
using Microsoft.Data.SqlClient;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class SqlSafetyGuardTests
{
    private static SqlSafetyGuard Guard(params string[] allowed) => new(allowed);

    private static SqlBindResult Bind(SqlSafetyGuard guard, string sql, IReadOnlyDictionary<string, object?>? parameters = null) =>
        guard.ValidateAndBind(sql, parameters);

    // ---------- Read-only SELECT passes ----------

    [Fact]
    public void SingleSelect_IsAllowed()
    {
        var result = Bind(Guard(), "SELECT * FROM dbo.Users WHERE Id = @id", new Dictionary<string, object?> { ["id"] = 1 });

        Assert.Equal("SELECT * FROM dbo.Users WHERE Id = @id", result.Sql);
        Assert.Single(result.Parameters);
        Assert.Equal("@id", result.Parameters[0].ParameterName);
        Assert.Equal(1, result.Parameters[0].Value);
    }

    [Fact]
    public void WithCte_IsAllowed()
    {
        var result = Bind(Guard(), "WITH cte AS (SELECT Id FROM dbo.T) SELECT * FROM cte");
        Assert.Contains("SELECT", result.Sql);
    }

    [Fact]
    public void ParenthesizedSelect_IsAllowed()
    {
        var result = Bind(Guard(), "(SELECT * FROM dbo.T)");
        Assert.Contains("SELECT", result.Sql);
    }

    // ---------- Destructive statements blocked ----------

    [Theory]
    [InlineData("INSERT INTO dbo.T (A) VALUES (1)")]
    [InlineData("UPDATE dbo.T SET A = 1")]
    [InlineData("DELETE FROM dbo.T")]
    [InlineData("MERGE dbo.T USING dbo.S ON 1=1 WHEN MATCHED THEN DELETE")]
    [InlineData("DROP TABLE dbo.T")]
    [InlineData("TRUNCATE TABLE dbo.T")]
    [InlineData("ALTER TABLE dbo.T ADD B int")]
    [InlineData("CREATE TABLE dbo.X (A int)")]
    [InlineData("EXEC dbo.SomeProc")]
    [InlineData("SELECT * FROM dbo.T INTO dbo.X")]
    public void DestructiveStatements_AreBlocked(string sql)
    {
        Assert.Throws<SqlSafetyException>(() => Bind(Guard(), sql));
    }

    [Fact]
    public void MultiStatement_IsBlocked()
    {
        var sql = "SELECT * FROM dbo.T; DROP TABLE dbo.T";
        var exception = Assert.Throws<SqlSafetyException>(() => Bind(Guard(), sql));
        Assert.Equal("invalid_statement", exception.Code);
    }

    [Fact]
    public void TrailingDestructiveStatement_IsBlocked()
    {
        var sql = "SELECT * FROM dbo.T; DELETE FROM dbo.T";
        Assert.Throws<SqlSafetyException>(() => Bind(Guard(), sql));
    }

    [Fact]
    public void CommentSmuggledDrop_IsBlocked()
    {
        var sql = "SELECT * FROM dbo.T /* ; DROP TABLE dbo.T */";
        Assert.Throws<SqlSafetyException>(() => Bind(Guard(), sql));
    }

    [Fact]
    public void LineCommentSmuggledDrop_IsBlocked()
    {
        var sql = "SELECT * FROM dbo.T --\n; DROP TABLE dbo.T";
        Assert.Throws<SqlSafetyException>(() => Bind(Guard(), sql));
    }

    // ---------- Allow-list override ----------

    [Fact]
    public void AllowedDestructiveCommand_IsPermitted()
    {
        var result = Bind(Guard("INSERT"), "INSERT INTO dbo.T (A) VALUES (1)");
        Assert.Contains("INSERT", result.Sql);
    }

    [Fact]
    public void NonAllowListedDestructive_StillBlocked()
    {
        var guard = Guard("INSERT");
        Assert.Throws<SqlSafetyException>(() => Bind(guard, "DELETE FROM dbo.T"));
    }

    // ---------- Parameter binding ----------

    [Fact]
    public void Parameters_BindTypedValues()
    {
        var result = Bind(
            Guard(),
            "SELECT * FROM dbo.T WHERE Id = @id AND Flag = @flag AND Name = @name",
            new Dictionary<string, object?>
            {
                ["id"] = 42,
                ["flag"] = true,
                ["name"] = "hello"
            });

        Assert.Equal(3, result.Parameters.Count);
        Assert.Equal(42, result.Parameters[0].Value);
        Assert.Equal(true, result.Parameters[1].Value);
        Assert.Equal("hello", result.Parameters[2].Value);
    }

    [Fact]
    public void NullParameter_BindsDbNull()
    {
        var result = Bind(Guard(), "SELECT * FROM dbo.T WHERE A = @a", new Dictionary<string, object?> { ["a"] = null });
        Assert.Equal(DBNull.Value, result.Parameters[0].Value);
    }

    [Fact]
    public void PlaceholderName_LeadingAtIsNormalized()
    {
        var result = Bind(Guard(), "SELECT * FROM dbo.T WHERE A = @a", new Dictionary<string, object?> { ["@a"] = 7 });
        Assert.Equal("@a", result.Parameters[0].ParameterName);
        Assert.Equal(7, result.Parameters[0].Value);
    }

    [Fact]
    public void NullSql_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Bind(Guard(), null!));
    }

    // ---------- Error taxonomy ----------

    [Fact]
    public void DestructiveCommand_ReportsForbiddenByPolicy()
    {
        var exception = Assert.Throws<SqlSafetyException>(() => Bind(Guard(), "DELETE FROM dbo.T"));
        Assert.Equal("forbidden_by_policy", exception.Code);
    }

    [Fact]
    public void EmptyParameterList_ReportsInvalidFilter()
    {
        var exception = Assert.Throws<SqlSafetyException>(() => Bind(
            Guard(),
            "SELECT * FROM dbo.T WHERE Id IN (@ids)",
            new Dictionary<string, object?> { ["ids"] = Array.Empty<int>() }));

        Assert.Equal("invalid_filter", exception.Code);
        Assert.Contains("empty list", exception.Message);
    }

    [Fact]
    public void NestedParameterList_ReportsInvalidFilter()
    {
        var exception = Assert.Throws<SqlSafetyException>(() => Bind(
            Guard(),
            "SELECT * FROM dbo.T WHERE Id IN (@ids)",
            new Dictionary<string, object?> { ["ids"] = new object[] { new[] { 1, 2 } } }));

        Assert.Equal("invalid_filter", exception.Code);
        Assert.Contains("nested", exception.Message);
    }

    // ---------- IN-list expansion ----------

    [Fact]
    public void ListParameter_InClause_ExpandsToMultipleParameters()
    {
        var result = Bind(
            Guard(),
            "SELECT * FROM dbo.T WHERE Id IN (@ids)",
            new Dictionary<string, object?> { ["ids"] = new[] { 3, 4 } });

        Assert.Equal("SELECT * FROM dbo.T WHERE Id IN (@ids_0, @ids_1)", result.Sql);
        Assert.Equal(2, result.Parameters.Count);
        Assert.Equal("@ids_0", result.Parameters[0].ParameterName);
        Assert.Equal(3, result.Parameters[0].Value);
        Assert.Equal("@ids_1", result.Parameters[1].ParameterName);
        Assert.Equal(4, result.Parameters[1].Value);
    }

    [Fact]
    public void ListParameter_UsedTwice_ExpandsEveryOccurrence()
    {
        var result = Bind(
            Guard(),
            "SELECT * FROM dbo.T WHERE A IN (@ids) OR B IN (@ids)",
            new Dictionary<string, object?> { ["ids"] = new[] { 1, 2 } });

        Assert.Equal("SELECT * FROM dbo.T WHERE A IN (@ids_0, @ids_1) OR B IN (@ids_0, @ids_1)", result.Sql);
        Assert.Equal(2, result.Parameters.Count);
    }

    [Fact]
    public void ListParameter_InsideLiteralsAndComments_IsNotRewritten()
    {
        var sql = "SELECT '@ids' AS s, [@ids] AS b /* @ids */, 1 AS n -- @ids";
        var result = Bind(
            Guard(),
            sql,
            new Dictionary<string, object?> { ["ids"] = new[] { 1, 2 } });

        Assert.Equal(sql, result.Sql);
        Assert.DoesNotContain("@ids_0", result.Sql);
    }

    [Fact]
    public void ListParameter_InsideNestedBlockComment_IsNotRewritten()
    {
        var sql = "SELECT 1 /* outer /* inner */ @ids */";
        var result = Bind(
            Guard(),
            sql,
            new Dictionary<string, object?> { ["ids"] = new[] { 1, 2 } });

        Assert.Equal(sql, result.Sql);
        Assert.DoesNotContain("@ids_0", result.Sql);
    }

    [Fact]
    public void InjectionPayload_RemainsALiteralValue()
    {
        const string payload = "'; DROP TABLE loan.B_Loan --";
        var result = Bind(
            Guard(),
            "SELECT @p AS echoed",
            new Dictionary<string, object?> { ["p"] = payload });

        Assert.Equal(payload, result.Parameters[0].Value);
    }
}