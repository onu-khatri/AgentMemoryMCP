using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Ef;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class MigrationScannerTests
{
    [Fact]
    public void Scan_ExcludesModelSnapshotAndFilesWithoutMigrationId()
    {
        var root = Path.Combine(Path.GetTempPath(), "aspnet-intel-tests", Guid.NewGuid().ToString("N"));
        var migrations = Path.Combine(root, "MigrationsManager", "Migrations");
        Directory.CreateDirectory(migrations);

        try
        {
            File.WriteAllText(Path.Combine(migrations, "20240101000000_Test.cs"), "public partial class Test { }");
            File.WriteAllText(Path.Combine(migrations, "20240101000000_Test.Designer.cs"), """
                [Migration("20240101000000_Test")]
                [DbContext(typeof(LibDbContext))]
                public partial class Test { }
                """);
            File.WriteAllText(Path.Combine(migrations, "LibDbContextModelSnapshot.cs"), """
                [DbContext(typeof(LibDbContext))]
                public partial class LibDbContextModelSnapshot : ModelSnapshot { }
                """);
            File.WriteAllText(Path.Combine(migrations, "NotAMigration.cs"), "public class NotAMigration { }");

            var scanner = new MigrationScanner(Options.Create(new TargetAppOptions
            {
                SolutionRoot = root,
                MigrationsPath = "MigrationsManager/Migrations"
            }));

            var migrationsFound = scanner.Scan();

            var migration = Assert.Single(migrationsFound);
            Assert.Equal("20240101000000_Test", migration.Id);
            Assert.True(migration.HasDesignerModel);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
