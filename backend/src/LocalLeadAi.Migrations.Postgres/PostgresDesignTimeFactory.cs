using LocalLeadAi.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LocalLeadAi.Migrations.Postgres;

public sealed class PostgresDesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(
            "Host=localhost;Database=design_time_only;Username=design_time_only",
            options => options.MigrationsAssembly(typeof(PostgresDesignTimeFactory).Assembly.FullName)).Options);
}
