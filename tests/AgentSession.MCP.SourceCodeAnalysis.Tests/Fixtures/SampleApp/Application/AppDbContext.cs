using Microsoft.EntityFrameworkCore;
using SampleApp.Domain;

namespace SampleApp.Application;

public class AppDbContext : DbContext
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseInMemoryDatabase("sample");
    }
}