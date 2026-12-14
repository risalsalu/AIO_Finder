using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using System;
using System.IO;

namespace LocalLeadAi.Infrastructure.Data;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // Search for appsettings.json in the API project directory
        var apiPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../../../src/LocalLeadAi.Api");
        if (!Directory.Exists(apiPath))
        {
            apiPath = Path.Combine(Directory.GetCurrentDirectory(), "../LocalLeadAi.Api");
        }
        if (!Directory.Exists(apiPath))
        {
            apiPath = Path.Combine(Directory.GetCurrentDirectory(), "src/LocalLeadAi.Api");
        }
        if (!Directory.Exists(apiPath))
        {
            apiPath = Directory.GetCurrentDirectory();
        }

        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiPath)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var builder = new DbContextOptionsBuilder<AppDbContext>();
        
        var dbProvider = configuration["DbProvider"] ?? "SqlServer";
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=localleadai_db;Trusted_Connection=True;MultipleActiveResultSets=true";

        if (dbProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            builder.UseSqlServer(connectionString);
        }
        else
        {
            builder.UseNpgsql(connectionString, options => options.MigrationsAssembly("LocalLeadAi.Migrations.Postgres"));
        }

        return new AppDbContext(builder.Options);
    }
}
