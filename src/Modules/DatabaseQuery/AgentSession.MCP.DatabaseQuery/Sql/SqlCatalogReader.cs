using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using Microsoft.Data.SqlClient;
using System.Diagnostics.CodeAnalysis;

namespace AgentSession.MCP.DatabaseQuery.Sql;

public sealed class SqlCatalogReader(SqlConnectionResolver resolver) : ISqlCatalogReader
{
    private readonly SqlConnectionResolver _resolver = resolver;

    private const string ColumnsSql = """
        SELECT s.name AS SchemaName, t.name AS TableName, c.name AS ColumnName,
               ty.name AS TypeName, c.max_length, c.precision, c.scale, c.is_nullable,
               c.is_identity, c.is_computed
        FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.columns c ON c.object_id = t.object_id
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id
        WHERE s.name = @schema AND t.name = @table
        ORDER BY c.column_id;
        """;

    private const string KeysSql = """
        SELECT kc.name AS ConstraintName, c.name AS ColumnName
        FROM sys.key_constraints kc
        JOIN sys.index_columns ic ON ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        JOIN sys.tables t ON t.object_id = kc.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE kc.type = 'PK' AND s.name = @schema AND t.name = @table;
        """;

    private const string IndexesSql = """
        SELECT i.name AS IndexName, c.name AS ColumnName, i.is_unique, i.filter_definition
        FROM sys.indexes i
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        JOIN sys.tables t ON t.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE i.type_desc <> 'HEAP' AND s.name = @schema AND t.name = @table
        ORDER BY i.name, ic.key_ordinal;
        """;

    private const string ForeignKeysSql = """
        SELECT fk.name AS FkName, pc.name AS ColumnName, rs.name AS RefSchema, rt.name AS RefTable, rc.name AS RefColumn,
               fk.delete_referential_action_desc AS DeleteBehavior
        FROM sys.foreign_keys fk
        JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
        JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
        JOIN sys.tables pt ON pt.object_id = fk.parent_object_id
        JOIN sys.schemas ps ON ps.schema_id = pt.schema_id
        JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
        JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id
        JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
        WHERE ps.name = @schema AND pt.name = @table;
        """;

    public async Task<TableDescriptionResult> DescribeTableAsync(string schema, string table, CancellationToken ct)
    {
        var resolution = _resolver.Resolve();
        if (!resolution.IsResolved)
        {
            return TableDescriptionResult.Failed(resolution.Error ?? "unavailable");
        }

        try
        {
            await using var connection = new SqlConnection(resolution.ConnectionString);
            await connection.OpenAsync(ct);

            var columns = await QueryColumnsAsync(connection, schema, table, ct);
            if (columns.Count == 0)
            {
                return TableDescriptionResult.Missing();
            }

            var keys = await QueryKeysAsync(connection, schema, table, ct);
            var indexes = await QueryIndexesAsync(connection, schema, table, ct);
            var foreignKeys = await QueryForeignKeysAsync(connection, schema, table, ct);

            return TableDescriptionResult.Ok(new RelationalTableDto(
                schema, table, "table", [], columns,
                keys.Count > 0 ? new PrimaryKeyDto(keys) : null,
                foreignKeys, indexes));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return TableDescriptionResult.Failed($"{schema}.{table}: {ExceptionDetails.Format(ex)}");
        }
    }

    [ExcludeFromCodeCoverage]
    private static async Task<List<ColumnDto>> QueryColumnsAsync(SqlConnection c, string schema, string table, CancellationToken ct)
    {
        var result = new List<ColumnDto>();
        await using var cmd = new SqlCommand(ColumnsSql, c);
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var maxLength = reader.GetInt16(4);
            var typeName = reader.GetString(3);
            var precision = reader.GetByte(5);
            var scale = reader.GetByte(6);
            result.Add(new ColumnDto(
                reader.GetString(2), [reader.GetString(2)], "object",
                FormatStoreType(typeName, maxLength, precision, scale),
                reader.GetBoolean(7), MaxLengthInUnits(typeName, maxLength),
                precision, scale, null, null,
                reader.GetBoolean(8) ? "identity" : reader.GetBoolean(9) ? "computed" : "none",
                false));
        }
        return result;
    }

    internal static string FormatStoreType(string typeName, short maxLength, byte precision, byte scale)
    {
        var type = typeName.ToLowerInvariant();
        return type switch
        {
            "nvarchar" or "nchar" => FormatLength(type, maxLength, 2),
            "varchar" or "char" or "varbinary" or "binary" => FormatLength(type, maxLength, 1),
            "decimal" or "numeric" => $"{type}({precision},{scale})",
            "datetime2" or "time" or "datetimeoffset" => $"{type}({scale})",
            "float" => precision == 53 ? "float" : $"float({precision})",
            "timestamp" or "rowversion" => "rowversion",
            _ => type
        };
    }

    private static string FormatLength(string type, short maxLength, int bytesPerChar) =>
        maxLength < 0 ? $"{type}(max)" : $"{type}({maxLength / bytesPerChar})";

    private static int? MaxLengthInUnits(string typeName, short maxLength)
    {
        if (maxLength <= 0)
            return null;

        var type = typeName.ToLowerInvariant();
        return type is "nvarchar" or "nchar" ? maxLength / 2 : maxLength;
    }

    [ExcludeFromCodeCoverage]
    private static async Task<List<string>> QueryKeysAsync(SqlConnection c, string schema, string table, CancellationToken ct)
    {
        var result = new List<string>();
        await using var cmd = new SqlCommand(KeysSql, c);
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(reader.GetString(1));
        }
        return result;
    }

    [ExcludeFromCodeCoverage]
    private static async Task<List<IndexDto>> QueryIndexesAsync(SqlConnection c, string schema, string table, CancellationToken ct)
    {
        var result = new List<IndexDto>();
        await using var cmd = new SqlCommand(IndexesSql, c);
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var byName = new Dictionary<string, IndexDto>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
        {
            var name = reader.GetString(0);
            var column = reader.GetString(1);
            var unique = reader.GetBoolean(2);
            var filter = reader.IsDBNull(3) ? null : reader.GetString(3);
            if (byName.TryGetValue(name, out var existing))
            {
                var cols = existing.Columns.ToList();
                cols.Add(column);
                byName[name] = existing with { Columns = cols };
            }
            else
            {
                byName[name] = new IndexDto(name, [column], unique, filter);
            }
        }
        result.AddRange(byName.Values);
        return result;
    }

    [ExcludeFromCodeCoverage]
    private static async Task<List<ForeignKeyDto>> QueryForeignKeysAsync(SqlConnection c, string schema, string table, CancellationToken ct)
    {
        var result = new List<ForeignKeyDto>();
        await using var cmd = new SqlCommand(ForeignKeysSql, c);
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new ForeignKeyDto(
                reader.GetString(0), [reader.GetString(1)],
                reader.GetString(2), reader.GetString(3), [reader.GetString(4)],
                reader.GetString(5)));
        }
        return result;
    }
}