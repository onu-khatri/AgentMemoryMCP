using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

namespace AgentSession.MCP.AspNetIntelligence.Ef;

public sealed class SchemaComparer : ISchemaComparer
{
    public IReadOnlyList<DifferenceDto> Compare(
        IReadOnlyList<RelationalTableDto> left,
        IReadOnlyList<RelationalTableDto> right,
        string leftLabel,
        string rightLabel)
    {
        var differences = new List<DifferenceDto>();
        var rightByName = right.ToDictionary(t => $"{t.Schema}.{t.Name}", StringComparer.OrdinalIgnoreCase);

        foreach (var l in left)
        {
            var key = $"{l.Schema}.{l.Name}";
            if (!rightByName.TryGetValue(key, out var r))
            {
                differences.Add(New($"missing_table", key, leftLabel, rightLabel, "table exists in {left} only"));
                continue;
            }

            var rightColumns = r.Columns.ToDictionary(c => c.StoreColumnName, StringComparer.OrdinalIgnoreCase);
            foreach (var c in l.Columns)
            {
                if (!rightColumns.TryGetValue(c.StoreColumnName, out var rc))
                {
                    differences.Add(New("missing_column", $"{key}.{c.StoreColumnName}", leftLabel, rightLabel, null));
                    continue;
                }

                if (!SqlTypeNormalizer.AreEquivalent(c.StoreType, rc.StoreType, out var representationalOnly))
                {
                    differences.Add(new DifferenceDto("type_mismatch", $"{key}.{c.StoreColumnName}",
                        c.StoreType, rc.StoreType, "review", "high", "Column type differs between sources.",
                        "Reconcile the schema definition."));
                }
                else if (representationalOnly)
                {
                    differences.Add(new DifferenceDto("type_mismatch", $"{key}.{c.StoreColumnName}",
                        c.StoreType, rc.StoreType, "info", "high",
                        "Column type differs only by a SQL Server representation or synonym.",
                        "No action unless the underlying definition must be identical."));
                }

                if (c.Nullable != rc.Nullable)
                {
                    differences.Add(new DifferenceDto("nullability_mismatch", $"{key}.{c.StoreColumnName}",
                        c.Nullable.ToString(), rc.Nullable.ToString(), "review", "high",
                        "Column nullability differs between sources.", "Reconcile the nullability."));
                }
            }

            var rightPk = r.PrimaryKey?.Columns ?? [];
            var leftPk = l.PrimaryKey?.Columns ?? [];
            if (!leftPk.OrderBy(x => x).SequenceEqual(rightPk.OrderBy(x => x)))
            {
                differences.Add(New("key_mismatch", key, leftLabel, rightLabel,
                    $"PK {string.Join(',', leftPk)} -> {string.Join(',', rightPk)}"));
            }
        }

        var leftByName = left.Select(t => $"{t.Schema}.{t.Name}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var r in right)
        {
            if (!leftByName.Contains($"{r.Schema}.{r.Name}"))
            {
                differences.Add(New("extra_table", $"{r.Schema}.{r.Name}", leftLabel, rightLabel, "table exists in {right} only"));
            }
        }

        return differences;
    }

    private static DifferenceDto New(string kind, string obj, string left, string right, string? explanation) =>
        new(kind, obj, left, right, "review", "medium", explanation ?? "Object differs between sources.",
            "Inspect both sources to reconcile the difference.");
}