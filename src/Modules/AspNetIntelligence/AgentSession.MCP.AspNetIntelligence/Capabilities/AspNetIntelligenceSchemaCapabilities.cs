using AgentSession.MCP.AspNetIntelligence.Caching;
using System.Collections.Concurrent;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Capabilities;

internal sealed class SchemaCapabilities(
    SnapshotParser snapshotParser,
    MigrationScanner scanner,
    ISqlCatalogReader sqlReader,
    SchemaComparer comparer,
    FingerprintStore fingerprintStore,
    IDatabaseQueryCapabilities databaseQuery,
    IOptions<McpServerOptions> serverOptions,
    AuditLogger audit) : IAspNetIntelligenceSchemaCapabilities
{
    private readonly FingerprintStore _store = fingerprintStore;
    private readonly McpServerOptions _limits = serverOptions.Value;
    private readonly AuditLogger _audit = audit;

    public ToolResult<IReadOnlyList<DbContextInfoDto>> ListDbContexts()
    {
        _audit.ToolInvoked("list_dbcontexts", null, didMutate: false);
        var model = snapshotParser.Parse();
        return ToolResult<IReadOnlyList<DbContextInfoDto>>.Ok(
        [
            new DbContextInfoDto("LibDbContext", "snapshot-owner", "MigrationsManager", model is not null, "authoritative"),
            new DbContextInfoDto("AppDbContext", "registered", "PersistenceLayer", true, "source-derived"),
            new DbContextInfoDto("HighPrivilegeDbContext", "registered", "PersistenceLayer", true, "source-derived")
        ], "source-derived", confidence: "medium");
    }

    public ToolResult<IReadOnlyList<RelationalTableDto>> SearchEfEntities(string? query = null, string? schema = null, int pageSize = 25, int page = 1)
    {
        _audit.ToolInvoked("search_ef_entities", null, didMutate: false);
        var model = snapshotParser.Parse();
        if (model is null)
        {
            return ToolResult<IReadOnlyList<RelationalTableDto>>.Fail(ErrorCodes.SnapshotMissing, "snapshot not found", "ef-snapshot", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SnapshotMissing));
        }

        IEnumerable<RelationalTableDto> tables = model.Tables;
        if (!string.IsNullOrWhiteSpace(query))
        {
            tables = tables.Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                       t.EntityTypes.Any(e => e.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }
        if (!string.IsNullOrWhiteSpace(schema))
        {
            tables = tables.Where(t => t.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase));
        }

        var pageSizeClamped = Math.Clamp(pageSize, 1, _limits.PageSizeMax);
        return ToolResult<IReadOnlyList<RelationalTableDto>>.Ok(
            tables.OrderBy(t => t.Schema).ThenBy(t => t.Name).Skip((Math.Max(1, page) - 1) * pageSizeClamped).Take(pageSizeClamped).ToList(),
            "ef-snapshot", fingerprint: model.Fingerprint, warnings: model.Warnings, confidence: AspNetIntelligenceConfidence.ForSuccess(model.Warnings));
    }

    public Task<ToolResult<SnapshotOverviewDto>> GetSnapshotInfo(CancellationToken cancellationToken)
    {
        _audit.ToolInvoked("get_snapshot_info", null, didMutate: false);
        var model = snapshotParser.Parse();
        if (model is null)
        {
            return Task.FromResult(ToolResult<SnapshotOverviewDto>.Fail(
                ErrorCodes.SnapshotMissing, "snapshot not found", "ef-migration-snapshot", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SnapshotMissing)));
        }

        var tables = model.Tables;
        _store.Set("ef-snapshot", model.Fingerprint, tables.Count.ToString(), TimeSpan.FromMinutes(5));
        return Task.FromResult(ToolResult<SnapshotOverviewDto>.Ok(new SnapshotOverviewDto(
            Found: true,
            Name: "LibDbContextModelSnapshot",
            Assembly: "MigrationsManager",
            Context: "LibDbContext",
            Fingerprint: model.Fingerprint,
            Schemas: tables.Select(t => t.Schema).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Tables: tables.Count,
            Columns: tables.Sum(t => t.Columns.Count),
            ForeignKeys: tables.Sum(t => t.ForeignKeys.Count),
            Indexes: tables.Sum(t => t.Indexes.Count)),
            "ef-migration-snapshot", fingerprint: model.Fingerprint, warnings: model.Warnings, confidence: AspNetIntelligenceConfidence.ForSuccess(model.Warnings)));
    }

    public async Task<ToolResult<MigrationPageDto>> ListMigrations(string state, int offset, int limit, CancellationToken ct)
    {
        _audit.ToolInvoked("list_migrations", null, didMutate: false);

        if (!Enum.TryParse<MigrationState>(state, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return ToolResult<MigrationPageDto>.Fail(
                ErrorCodes.InvalidFilter, "state must be applied, pending, or all", "migrations", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
        }

        var pageOffset = Math.Max(0, offset);
        var pageLimit = Math.Clamp(limit, 1, _limits.PageSizeMax);
        var compiled = scanner.Scan();
        var compiledById = compiled.ToDictionary(m => m.Id, StringComparer.Ordinal);

        if (parsed is MigrationState.All)
        {
            var page = compiled
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Skip(pageOffset)
                .Take(pageLimit)
                .ToList();
            return ToolResult<MigrationPageDto>.Ok(
                new MigrationPageDto("all", compiled.Count, page, PendingDetectionAvailable: false, PendingDetectionMode: "compiled-vs-applied"), "migrations");
        }

        var applied = new List<string>();
        var appliedOffset = 0;
        while (true)
        {
            var page = await databaseQuery.ListMigrations("applied", appliedOffset, 1000, ct);
            if (page.Error is not null)
            {
                return ToolResult<MigrationPageDto>.Fail(page.Error.Code, page.Error.Message, "migrations", AspNetIntelligenceConfidence.ForFailure(page.Error.Code));
            }

            var items = page.Data?.Items ?? [];
            applied.AddRange(items);
            appliedOffset += items.Count;
            if (items.Count == 0 || appliedOffset >= (page.Data?.TotalCount ?? 0))
            {
                break;
            }
        }

        var appliedSet = applied.ToHashSet(StringComparer.Ordinal);

        if (parsed is MigrationState.Applied)
        {
            var appliedItems = applied
                .OrderBy(id => id, StringComparer.Ordinal)
                .Skip(pageOffset)
                .Take(pageLimit)
                .Select(id => compiledById.TryGetValue(id, out var info)
                    ? info
                    : new MigrationInfo(id, id, false, "typeof(LibDbContext)"))
                .ToList();

            return ToolResult<MigrationPageDto>.Ok(
                new MigrationPageDto("applied", applied.Count, appliedItems, PendingDetectionAvailable: true, PendingDetectionMode: "compiled-vs-applied"), "migrations");
        }

        var pending = compiled
            .Where(m => !appliedSet.Contains(m.Id))
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
        var pendingItems = pending.Skip(pageOffset).Take(pageLimit).ToList();

        return ToolResult<MigrationPageDto>.Ok(
            new MigrationPageDto("pending", pending.Count, pendingItems, PendingDetectionAvailable: true, PendingDetectionMode: "compiled-vs-applied"), "migrations");
    }

    public async Task<ToolResult<SchemaComparisonResultDto>> CompareSchemaSources(
        string left, string right, string? schema = null, string? table = null, CancellationToken ct = default)
    {
        _audit.ToolInvoked("compare_schema_sources", null, didMutate: false);

        if (left == "snapshot" && right == "live")
        {
            var snapshot = snapshotParser.Parse();
            if (snapshot is null)
            {
                return ToolResult<SchemaComparisonResultDto>.Fail(ErrorCodes.SnapshotMissing, "snapshot not found", "drift", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SnapshotMissing));
            }

            IEnumerable<RelationalTableDto> leftTables = snapshot.Tables;
            if (!string.IsNullOrWhiteSpace(schema))
            {
                leftTables = leftTables.Where(t => t.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(table))
            {
                leftTables = leftTables.Where(t => t.Name.Equals(table, StringComparison.OrdinalIgnoreCase));
            }

            var leftList = leftTables.ToList();
            var scopeWarnings = new List<string>();
            var maxTables = Math.Max(1, _limits.MaxTablesToCompare);
            if (leftList.Count > maxTables)
            {
                scopeWarnings.Add(
                    $"Compared the first {maxTables} of {leftList.Count} snapshot tables; narrow the scope with 'schema' or 'table' to see the rest.");
                leftList = leftList.Take(maxTables).ToList();
            }

            var liveByKey = new ConcurrentDictionary<string, RelationalTableDto>(StringComparer.OrdinalIgnoreCase);
            var errors = new ConcurrentBag<string>();
            await Parallel.ForEachAsync(
                leftList,
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, _limits.SchemaCompareConcurrency), CancellationToken = ct },
                async (t, token) =>
                {
                    var described = await sqlReader.DescribeTableAsync(t.Schema, t.Name, token);
                    if (described.Table is not null)
                    {
                        liveByKey[$"{t.Schema}.{t.Name}"] = described.Table;
                    }
                    else if (described.Error is not null)
                    {
                        errors.Add(described.Error);
                    }
                });

            var live = leftList
                .Where(t => liveByKey.ContainsKey($"{t.Schema}.{t.Name}"))
                .Select(t => liveByKey[$"{t.Schema}.{t.Name}"])
                .ToList();

            if (errors.Count > 0 && live.Count == 0)
            {
                return ToolResult<SchemaComparisonResultDto>.Fail(ErrorCodes.DatabaseUnavailable, string.Join("; ", errors), "drift", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.DatabaseUnavailable));
            }

            var differences = comparer.Compare(leftList, live, "snapshot", "live");
            var result = new SchemaComparisonResultDto(
                differences,
                TablesCompared: leftList.Count,
                ColumnsCompared: leftList.Sum(t => t.Columns.Count),
                Sources: ["snapshot", "live"],
                Schema: schema,
                Table: table);

            return ToolResult<SchemaComparisonResultDto>.Ok(
                result, "drift", warnings: errors.Concat(snapshot.Warnings).Concat(scopeWarnings).ToList(), confidence: "medium");
        }

        return ToolResult<SchemaComparisonResultDto>.Fail(
            ErrorCodes.InvalidFilter, "supported comparison: left=snapshot right=live", "drift", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
    }

    public ToolResult<RelationalTableDto?> GetSnapshotTableSchema(string schema, string table)
    {
        var model = snapshotParser.Parse();
        if (model is null)
        {
            return ToolResult<RelationalTableDto?>.Fail(ErrorCodes.SnapshotMissing, "snapshot not found", "ef-migration-snapshot", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SnapshotMissing));
        }

        var match = model.Tables.FirstOrDefault(t =>
            t.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase) && t.Name.Equals(table, StringComparison.OrdinalIgnoreCase));
        return match is null
            ? ToolResult<RelationalTableDto?>.Fail(ErrorCodes.NotFound, $"{schema}.{table} not found", "ef-migration-snapshot", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotFound))
            : ToolResult<RelationalTableDto?>.Ok(match, "ef-migration-snapshot", fingerprint: model.Fingerprint, warnings: model.Warnings, confidence: AspNetIntelligenceConfidence.ForSuccess(model.Warnings));
    }
}



