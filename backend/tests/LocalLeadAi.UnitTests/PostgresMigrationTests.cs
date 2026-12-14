using LocalLeadAi.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalLeadAi.UnitTests;

public class PostgresMigrationTests
{
    [Fact]
    public void PostgresUsesOnlyItsOwnMigrationAndPreservesApplicationTables()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused", options =>
                options.MigrationsAssembly("LocalLeadAi.Migrations.Postgres")).Options);
        var migrations = db.Database.GetMigrations().ToArray();
        Assert.Contains(migrations, m => m.EndsWith("_InitialPostgres"));
        Assert.Contains(migrations, m => m.EndsWith("_AddCompanyTenants"));
        var script = db.GetService<IMigrator>().GenerateScript();
        Assert.Contains("\"CompanySlug\"", script);
        foreach (var table in new[] { "Users", "Businesses", "Leads", "RefreshTokens", "WebsiteAnalyses", "LeadScores", "ApiCaches", "LeadTimelines", "SearchHistories", "LocationHistories" })
            Assert.Contains($"CREATE TABLE \"{table}\"", script);
        Assert.Contains("jsonb", script);
        Assert.DoesNotContain("nvarchar", script);
        Assert.DoesNotContain("uniqueidentifier", script);
    }

    [Fact]
    public void SqlServerStillUsesOriginalMigrationChain()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=unused;User Id=unused;Password=unused").Options);
        var migrations = db.Database.GetMigrations().ToArray();
        Assert.NotEmpty(migrations);
        Assert.Contains(migrations, migration => migration.EndsWith("_InitialCreate"));
        Assert.Contains(migrations, migration => migration.EndsWith("_AddCompanyTenants"));
        var script = db.GetService<IMigrator>().GenerateScript();
        Assert.Contains("ADD [CompanySlug] nvarchar(50)", script);
        Assert.DoesNotContain(migrations, migration => migration.EndsWith("_InitialPostgres"));
    }
}
