using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Ef;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class SnapshotParserTests
{
    private const string Snapshot = """
        public class LibDbContextModelSnapshot
        {
            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                modelBuilder.Entity("Sample.Parent", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");
                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));
                    b.Property<string>("Name").HasColumnType("nvarchar(50)");
                    b.OwnsOne("Sample.LocString", "Video", b1 =>
                    {
                        b1.Property<int>("ParentId").HasColumnType("int");
                        b1.Property<string>("Default").HasColumnType("nvarchar(50)").HasColumnName("Video");
                        b1.ToTable("Parent", "dbo");
                    });
                    b.HasKey("Id");
                    b.ToTable("Parent", "dbo");
                });

                modelBuilder.Entity("Sample.Child", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");
                    b.Property<int>("ParentId").HasColumnType("int");
                    b.Property<Guid?>("ExternalId").HasColumnType("uniqueidentifier");
                    b.HasKey("Id");
                    b.HasOne("Sample.Parent", "Parent")
                        .WithMany()
                        .HasForeignKey("ParentId")
                        .OnDelete(DeleteBehavior.Restrict);
                    b.ToTable("Child", "dbo");
                });

                modelBuilder.Entity("Sample.Keyless", b =>
                {
                    b.Property<string>("Value").HasColumnType("nvarchar(max)");
                    b.ToTable("Keyless", "dbo");
                });
            }
        }
        """;

    [Fact]
    public void ParseText_DeduplicatesIdentityColumn()
    {
        var model = Parser().ParseText(Snapshot);
        var parent = model.Tables.Single(t => t.Name == "Parent");

        var id = Assert.Single(parent.Columns, c => c.StoreColumnName == "Id");
        Assert.Equal("int", id.StoreType);
        Assert.Equal("identity", id.Generation);
        Assert.False(id.Nullable);
        Assert.True(parent.Columns.Single(c => c.StoreColumnName == "Name").Nullable);
    }

    [Fact]
    public void ParseText_OwnedType_UsesColumnNameAndSkipsOwnerShadowKey()
    {
        var model = Parser().ParseText(Snapshot);
        var parent = model.Tables.Single(t => t.Name == "Parent");

        Assert.Contains(parent.Columns, c => c.StoreColumnName == "Video");
        Assert.DoesNotContain(parent.Columns, c => c.StoreColumnName == "ParentId");
    }

    [Fact]
    public void ParseText_NullableValueType_IsNullable()
    {
        var model = Parser().ParseText(Snapshot);
        var child = model.Tables.Single(t => t.Name == "Child");

        Assert.True(child.Columns.Single(c => c.StoreColumnName == "ExternalId").Nullable);
        Assert.False(child.Columns.Single(c => c.StoreColumnName == "ParentId").Nullable);
    }

    [Fact]
    public void ParseText_ResolvesForeignKeyPrincipal()
    {
        var model = Parser().ParseText(Snapshot);
        var child = model.Tables.Single(t => t.Name == "Child");

        var fk = Assert.Single(child.ForeignKeys);
        Assert.Equal("Parent", fk.PrincipalTable);
        Assert.Equal("dbo", fk.PrincipalSchema);
        Assert.Equal(["Id"], fk.PrincipalColumns);
        Assert.Empty(model.Warnings);
    }

    [Fact]
    public void ParseText_KeylessTable_HasStableEmptyPrimaryKey()
    {
        var model = Parser().ParseText(Snapshot);
        var keyless = model.Tables.Single(t => t.Name == "Keyless");

        Assert.NotNull(keyless.PrimaryKey);
        Assert.Empty(keyless.PrimaryKey!.Columns);
    }

    private static SnapshotParser Parser() =>
        new(Options.Create(new TargetAppOptions()));
}
