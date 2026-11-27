using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace AgentSession.MCP.AspNetIntelligence.Ef;

public sealed class SnapshotParser(IOptions<TargetAppOptions> options) : ISnapshotParser
{
    private readonly TargetAppOptions _options = options.Value;

    public SnapshotModel? Parse()
    {
        var path = Path.Combine(_options.SolutionRoot, _options.MigrationsPath, "LibDbContextModelSnapshot.cs");
        if (!File.Exists(path))
        {
            return null;
        }

        return ParseText(File.ReadAllText(path));
    }

    public SnapshotModel ParseText(string snapshotText)
    {
        var tree = CSharpSyntaxTree.ParseText(snapshotText);
        var root = tree.GetRoot();
        var drafts = new Dictionary<string, EntityDraft>(StringComparer.Ordinal);

        foreach (var entity in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (GetMethodName(entity) != "Entity" || entity.ArgumentList.Arguments.Count < 2)
            {
                continue;
            }

            var clrType = GetStringArgument(entity.ArgumentList.Arguments[0]);
            if (clrType is null || entity.ArgumentList.Arguments[1].Expression is not LambdaExpressionSyntax lambda ||
                lambda.Body is not BlockSyntax block)
            {
                continue;
            }

            if (!drafts.TryGetValue(clrType, out var draft))
            {
                draft = new EntityDraft(clrType);
                drafts[clrType] = draft;
            }

            foreach (var statement in block.Statements.OfType<ExpressionStatementSyntax>())
            {
                if (statement.Expression is not InvocationExpressionSyntax call)
                {
                    continue;
                }

                if (GetMethodName(call) == "UseIdentityColumn")
                {
                    continue;
                }

                if (GetMethodName(call) is "OwnsOne" or "OwnsMany")
                {
                    ParseOwned(call, draft);
                    continue;
                }

                var rootCall = FindRootCall(call);
                if (rootCall is null)
                {
                    continue;
                }

                switch (GetMethodName(rootCall))
                {
                    case "Property":
                        ParseProperty(call, rootCall, draft.Columns);
                        break;
                    case "HasKey":
                    case "HasAlternateKey":
                        draft.PrimaryKey.AddRange(GetStringArguments(rootCall));
                        break;
                    case "HasIndex":
                        ParseIndex(call, rootCall, draft.Indexes);
                        break;
                    case "HasOne":
                        ParseForeignKey(call, rootCall, draft.ForeignKeys);
                        break;
                    case "ToTable":
                        draft.TableName = GetStringArgument(rootCall.ArgumentList.Arguments[0]);
                        if (rootCall.ArgumentList.Arguments.Count > 1)
                        {
                            draft.Schema = GetStringArgument(rootCall.ArgumentList.Arguments[1]) ?? draft.Schema;
                        }
                        break;
                }
            }
        }

        var warnings = new List<string>();
        var tablesWithNames = drafts.Values.Where(d => !string.IsNullOrWhiteSpace(d.TableName)).ToList();
        var byClrType = tablesWithNames.ToDictionary(d => d.ClrType, StringComparer.Ordinal);
        var tables = new List<RelationalTableDto>();

        foreach (var draft in tablesWithNames)
        {
            var columns = DeduplicateColumns(draft.Columns);
            var foreignKeys = ResolveForeignKeys(draft, byClrType, warnings);
            tables.Add(new RelationalTableDto(
                draft.Schema,
                draft.TableName!,
                "table",
                [draft.ClrType],
                columns,
                new PrimaryKeyDto(draft.PrimaryKey.Distinct(StringComparer.Ordinal).ToList()),
                foreignKeys,
                draft.Indexes));
        }

        return new SnapshotModel(tables, ComputeFingerprint(tables), warnings);
    }

    private static InvocationExpressionSyntax? FindRootCall(InvocationExpressionSyntax call) =>
        call.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => GetMethodName(i) is "Property" or "HasKey" or "HasAlternateKey" or "HasIndex" or "HasOne" or "ToTable");

    private static void ParseOwned(InvocationExpressionSyntax call, EntityDraft draft)
    {
        var lambda = call.ArgumentList.Arguments
            .Select(a => a.Expression)
            .OfType<LambdaExpressionSyntax>()
            .FirstOrDefault();
        if (lambda?.Body is not BlockSyntax block)
        {
            return;
        }

        var ownerName = draft.ClrType.Split('.').LastOrDefault() ?? string.Empty;

        foreach (var statement in block.Statements.OfType<ExpressionStatementSyntax>())
        {
            if (statement.Expression is not InvocationExpressionSyntax ownedCall ||
                GetMethodName(ownedCall) == "UseIdentityColumn")
            {
                continue;
            }

            var rootCall = FindRootCall(ownedCall);
            if (rootCall is null || GetMethodName(rootCall) != "Property")
            {
                continue;
            }

            var propertyName = GetStringArgument(rootCall.ArgumentList.Arguments[0]);
            if (propertyName is null || propertyName.Equals(ownerName + "Id", StringComparison.Ordinal))
            {
                continue;
            }

            var config = CollectConfig(ownedCall);
            ParseProperty(ownedCall, rootCall, draft.Columns, GetConfigString(config, "HasColumnName"));
        }
    }

    private static void ParseProperty(
        InvocationExpressionSyntax call,
        InvocationExpressionSyntax rootCall,
        List<ColumnDto> columns,
        string? storeColumnName = null)
    {
        var propertyName = GetStringArgument(rootCall.ArgumentList.Arguments[0]);
        var clrType = rootCall.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax generic }
            ? generic.TypeArgumentList.Arguments[0].ToString()
            : "object";
        if (propertyName is null)
        {
            return;
        }

        var config = CollectConfig(call);
        var nullable = IsNullable(clrType, config);
        var isComputed = config.ContainsKey("HasComputedColumnSql");
        var isRowVersion = config.ContainsKey("IsConcurrencyToken");
        var generation = isComputed ? "computed" : config.ContainsKey("ValueGeneratedOnAdd") ? "identity" : "none";

        columns.Add(new ColumnDto(
            storeColumnName ?? propertyName, [propertyName], clrType,
            GetConfigString(config, "HasColumnType") ?? "unknown",
            nullable,
            GetConfigInt(config, "HasMaxLength"),
            GetConfigInt(config, "HasPrecision"),
            null,
            GetConfigString(config, "HasDefaultValueSql"),
            GetConfigString(config, "HasComputedColumnSql"),
            generation,
            isRowVersion));
    }

    private static bool IsNullable(string clrType, Dictionary<string, List<string>> config)
    {
        if (config.ContainsKey("IsRequired"))
            return false;

        var type = clrType.Trim();
        if (type.EndsWith('?'))
            return true;

        return !NonNullableValueTypes.Contains(type);
    }

    private static readonly HashSet<string> NonNullableValueTypes = new(StringComparer.Ordinal)
    {
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong",
        "float", "double", "decimal", "char", "DateTime", "DateTimeOffset", "TimeSpan",
        "Guid", "DateOnly", "TimeOnly", "byte[]",
        "System.Boolean", "System.Byte", "System.SByte", "System.Int16", "System.UInt16",
        "System.Int32", "System.UInt32", "System.Int64", "System.UInt64", "System.Single",
        "System.Double", "System.Decimal", "System.Char", "System.DateTime",
        "System.DateTimeOffset", "System.TimeSpan", "System.Guid", "System.DateOnly",
        "System.TimeOnly", "System.Byte[]"
    };

    private static void ParseIndex(InvocationExpressionSyntax call, InvocationExpressionSyntax rootCall, List<IndexDto> indexes)
    {
        var columns = GetStringArguments(rootCall);
        var config = CollectConfig(call);
        indexes.Add(new IndexDto(
            GetConfigString(config, "HasDatabaseName") ?? string.Join("_", columns),
            columns, config.ContainsKey("IsUnique"), GetConfigString(config, "HasFilter")));
    }

    private static void ParseForeignKey(InvocationExpressionSyntax call, InvocationExpressionSyntax rootCall, List<PendingForeignKey> foreignKeys)
    {
        var principalClrType = GetPrincipalClrType(rootCall);
        var hasForeignKey = call.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => GetMethodName(i) == "HasForeignKey");
        var columnNames = hasForeignKey is null ? [] : GetStringArguments(hasForeignKey);
        if (columnNames.Count == 0)
        {
            return;
        }

        var hasPrincipalKey = call.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => GetMethodName(i) == "HasPrincipalKey");
        var principalColumns = hasPrincipalKey is null ? [] : GetStringArguments(hasPrincipalKey);

        var onDelete = call.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => GetMethodName(i) == "OnDelete");
        var deleteBehavior = onDelete?.ArgumentList.Arguments.FirstOrDefault()?.Expression.ToString()
            .Split('.').LastOrDefault() ?? "Restrict";

        var constraint = call.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(i => GetMethodName(i) == "HasConstraintName");
        var constraintName = constraint is null ? null : GetStringArgument(constraint.ArgumentList.Arguments.FirstOrDefault());
        var name = constraintName ?? "FK_" + string.Join("_", columnNames);

        foreignKeys.Add(new PendingForeignKey(
            name, columnNames, principalClrType ?? string.Empty, principalColumns, deleteBehavior));
    }

    private static string? GetPrincipalClrType(InvocationExpressionSyntax hasOne)
    {
        var first = hasOne.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        if (first is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return literal.Token.ValueText;
        }

        if (first is TypeOfExpressionSyntax typeOf)
        {
            return typeOf.Type.ToString();
        }

        return hasOne.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax generic }
            ? generic.TypeArgumentList.Arguments.FirstOrDefault()?.ToString()
            : null;
    }

    private static IReadOnlyList<ForeignKeyDto> ResolveForeignKeys(
        EntityDraft draft,
        IReadOnlyDictionary<string, EntityDraft> byClrType,
        List<string> warnings)
    {
        var resolved = new List<ForeignKeyDto>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pending in draft.ForeignKeys)
        {
            var key = pending.Name + "|" + string.Join(",", pending.Columns);
            if (!seen.Add(key))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(pending.PrincipalClrType) ||
                !byClrType.TryGetValue(pending.PrincipalClrType, out var principal))
            {
                warnings.Add($"Unresolved foreign key {pending.Name} on {draft.Schema}.{draft.TableName}: principal type '{pending.PrincipalClrType}' was not mapped.");
                resolved.Add(new ForeignKeyDto(
                    pending.Name, pending.Columns, "dbo", "<unresolved>", [], pending.DeleteBehavior));
                continue;
            }

            var principalColumns = pending.PrincipalColumns.Count > 0
                ? pending.PrincipalColumns
                : principal.PrimaryKey.Distinct(StringComparer.Ordinal).ToList();

            resolved.Add(new ForeignKeyDto(
                pending.Name,
                pending.Columns,
                principal.Schema,
                principal.TableName!,
                principalColumns,
                pending.DeleteBehavior));
        }

        return resolved;
    }

    private static IReadOnlyList<ColumnDto> DeduplicateColumns(IReadOnlyList<ColumnDto> columns)
    {
        var result = new List<ColumnDto>();
        var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in columns)
        {
            if (!indexByName.TryGetValue(column.StoreColumnName, out var index))
            {
                indexByName[column.StoreColumnName] = result.Count;
                result.Add(column);
                continue;
            }

            var existing = result[index];
            var best = existing.StoreType.Equals("unknown", StringComparison.OrdinalIgnoreCase) &&
                       !column.StoreType.Equals("unknown", StringComparison.OrdinalIgnoreCase)
                ? column
                : existing;
            var other = ReferenceEquals(best, existing) ? column : existing;

            result[index] = best with
            {
                MappedPropertyNames = existing.MappedPropertyNames
                    .Concat(column.MappedPropertyNames)
                    .Distinct(StringComparer.Ordinal)
                    .ToList(),
                MaxLength = best.MaxLength ?? other.MaxLength,
                Precision = best.Precision ?? other.Precision,
                Scale = best.Scale ?? other.Scale,
                DefaultValueSql = best.DefaultValueSql ?? other.DefaultValueSql,
                ComputedColumnSql = best.ComputedColumnSql ?? other.ComputedColumnSql,
                Generation = best.Generation != "none" ? best.Generation : other.Generation,
                ConcurrencyToken = existing.ConcurrencyToken || column.ConcurrencyToken
            };
        }

        return result;
    }

    private static Dictionary<string, List<string>> CollectConfig(InvocationExpressionSyntax call)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var node in call.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
        {
            var name = GetMethodName(node);
            if (name is null || result.ContainsKey(name))
            {
                continue;
            }

            result[name] = node.ArgumentList.Arguments
                .Select(a => a.Expression.ToString())
                .ToList();
        }
        return result;
    }

    private static string? GetConfigString(Dictionary<string, List<string>> config, string method) =>
        config.TryGetValue(method, out var values) && values.Count > 0
            ? values[0].Trim('"')
            : null;

    private static int? GetConfigInt(Dictionary<string, List<string>> config, string method)
    {
        var value = GetConfigString(config, method);
        return int.TryParse(value, out var parsed) ? parsed : null;
    }

    private static string? GetMethodName(InvocationExpressionSyntax invocation)
    {
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            IdentifierNameSyntax identifier => identifier.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };
    }

    private static string? GetStringArgument(ArgumentSyntax? argument)
    {
        return argument?.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText
            : null;
    }

    private static IReadOnlyList<string> GetStringArguments(InvocationExpressionSyntax invocation) =>
        invocation.ArgumentList.Arguments.Select(GetStringArgument).Where(a => a is not null).Cast<string>().ToList();

    public static string ComputeFingerprint(IReadOnlyList<RelationalTableDto> tables)
    {
        var sb = new StringBuilder();
        foreach (var table in tables.OrderBy(t => t.Schema).ThenBy(t => t.Name))
        {
            sb.Append(table.Schema).Append('.').Append(table.Name).Append(':');
            sb.Append(string.Join(',', table.Columns.OrderBy(c => c.StoreColumnName).Select(c =>
                $"{c.StoreColumnName}|{c.StoreType}|{c.Nullable}"))).Append(';');
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return "sha256:" + Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private sealed class EntityDraft(string clrType)
    {
        public string ClrType { get; } = clrType;
        public string? TableName { get; set; }
        public string Schema { get; set; } = "dbo";
        public List<ColumnDto> Columns { get; } = [];
        public List<string> PrimaryKey { get; } = [];
        public List<PendingForeignKey> ForeignKeys { get; } = [];
        public List<IndexDto> Indexes { get; } = [];
    }

    private sealed record PendingForeignKey(
        string Name,
        IReadOnlyList<string> Columns,
        string PrincipalClrType,
        IReadOnlyList<string> PrincipalColumns,
        string DeleteBehavior);
}
