using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Hangfire;
using Hangfire.PostgreSql;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using LocalLeadAi.Infrastructure.Security;
using LocalLeadAi.Infrastructure.Services;
using StackExchange.Redis;

namespace LocalLeadAi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        var dbProvider = configuration["DbProvider"] ?? "PostgreSQL";
        var connectionString = configuration.GetConnectionString("DefaultConnection") 
            ?? throw new System.InvalidOperationException("DefaultConnection connection string not found.");

        if (dbProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(connectionString,
                    o => o.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));
        }
        else
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(connectionString,
                    o => o.MigrationsAssembly("LocalLeadAi.Migrations.Postgres")));
        }

        // 2. Repositories & Unit of Work
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // 3. Security
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtProvider, JwtProvider>();

        // 4. External Search APIs
        services.AddHttpClient<OverpassSearchService>();
        services.AddHttpClient<GooglePlacesSearchService>();
        services.AddScoped<INearbySearchService, NearbySearchDispatcher>();
        services.AddOptions<LocalAgentOptions>().Bind(configuration.GetSection("LocalAgent"))
            .Validate(options => options.IsValid(), "LocalAgent requires a loopback HTTP URL, a 32-character service key, and a timeout of 1-60 seconds.")
            .ValidateOnStart();
        services.AddHttpClient<WebsiteAnalysisService>();
        services.AddHttpClient<LocalAgentClient>().ConfigurePrimaryHttpMessageHandler(() =>
            new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, MaxResponseHeadersLength = 32 });
        services.AddScoped<IWebsiteAnalysisService, AgentWebsiteAnalysisService>();
        services.AddScoped<ILeadRefreshService, LeadRefreshService>();
        if (!string.IsNullOrWhiteSpace(configuration["PasswordReset:Smtp:Host"]) && !string.IsNullOrWhiteSpace(configuration["PasswordReset:Smtp:From"])) { services.AddScoped<IPasswordResetDelivery, SmtpPasswordResetDelivery>(); } else { services.AddScoped<IPasswordResetDelivery, LocalPasswordResetDelivery>(); }
        services.AddHttpClient<ILocationService, LocationService>();

        // 5. Redis Connection multiplexer (optional/graceful fallback if offline)
        var redisConnString = configuration["Redis:ConnectionString"];
        if (!string.IsNullOrEmpty(redisConnString))
        {
            try
            {
                var redisConnection = ConnectionMultiplexer.Connect(redisConnString);
                services.AddSingleton<IConnectionMultiplexer>(redisConnection);
            }
            catch
            {
                // Graceful fallback if Redis is unavailable locally
            }
        }

        // 6. Hangfire Background Jobs
        services.AddHangfire(config =>
        {
            config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                  .UseSimpleAssemblyNameTypeSerializer()
                  .UseRecommendedSerializerSettings();

            if (dbProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                config.UseSqlServerStorage(connectionString);
            }
            else
            {
                config.UsePostgreSqlStorage(options =>
                {
                    options.UseNpgsqlConnection(connectionString);
                });
            }
        });

        services.AddHangfireServer(options =>
            options.WorkerCount = Math.Clamp(configuration.GetValue<int?>("Hangfire:WorkerCount") ?? 2, 1, 4));

        return services;
    }
}
