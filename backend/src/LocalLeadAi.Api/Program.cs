using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Hangfire;
using LocalLeadAi.Api.Middleware;
using LocalLeadAi.Application;
using LocalLeadAi.Infrastructure;
using LocalLeadAi.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);
if (OperatingSystem.IsWindows())
    PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;
else
    PdfSharp.Fonts.GlobalFontSettings.FontResolver = new LocalLeadAi.Api.LinuxFontResolver();

// 1. Configure Serilog Logging
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/localleadai-.txt", rollingInterval: RollingInterval.Day)
    .CreateLogger();

builder.Host.UseSerilog();

try
{
    Log.Information("Starting Local Lead AI Web API");

    // 2. Add Projects Dependency Registrations
    builder.Services.AddApplicationServices();
    builder.Services.AddInfrastructureServices(builder.Configuration);
    builder.Services.AddScoped<LocalLeadAi.Application.Interfaces.IScheduledDiscoveryService, LocalLeadAi.Api.Services.ScheduledDiscoveryService>();
    builder.Services.AddScoped<LocalLeadAi.Api.Services.ContactBatchService>();
    builder.Services.AddScoped<LocalLeadAi.Api.Services.IDailyEvidenceSource, LocalLeadAi.Api.Services.DailyEvidenceSource>();
    builder.Services.AddScoped<LocalLeadAi.Api.Services.DailyQualificationService>();

    // 3. Add Controllers & Endpoints
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
            options.JsonSerializerOptions.Converters.Add(new LocalLeadAi.Api.Serialization.UtcDateTimeJsonConverter());
        });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddHealthChecks();
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = 429;
        options.AddPolicy("sales-drafts", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
        options.AddPolicy("discovery", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            { PermitLimit = 4, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
        options.AddPolicy("assistant", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    });

    // 4. Configure Swagger
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "Local Lead AI API",
            Version = "v1",
            Description = "API for AI Powered Local Business Lead Finder & CRM"
        });
        
        options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\""
        });

        options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
        {
            {
                new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Reference = new Microsoft.OpenApi.Models.OpenApiReference
                    {
                        Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

    // 5. Configure JWT Authentication
    var secretKey = builder.Configuration["Jwt:Secret"] 
        ?? throw new InvalidOperationException("JWT Secret is not configured.");
    if (Encoding.UTF8.GetByteCount(secretKey) < 32)
        throw new InvalidOperationException("Configure Jwt__Secret with at least 32 bytes before starting the API.");
    
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "LocalLeadAi",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "LocalLeadAi",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            ClockSkew = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var id = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(id, out var userId)) { context.Fail("Invalid user."); return; }
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
                if (user == null || principal?.FindFirst("credentialVersion")?.Value !=
                    LocalLeadAi.Infrastructure.Security.JwtProvider.GetCredentialStamp(user) ||
                    !principal.IsInRole(user.Role.ToString()))
                    context.Fail("Session is no longer valid.");
            }
        };
    });

    // 6. Configure CORS
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("CorsPolicy", policy =>
        {
            policy.WithOrigins("http://localhost:5173", "http://localhost:3000")
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        });
    });

    var app = builder.Build();

    // 7. Configure Middleware Pipeline
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseCors("CorsPolicy");

    app.UseAuthentication();
    app.UseRateLimiter();
    app.UseAuthorization();

    // 9. Automate Startup Database Migration & Seeding
    using (var scope = app.Services.CreateScope())
    {
        var services = scope.ServiceProvider;
        try
        {
            var dbContext = services.GetRequiredService<AppDbContext>();
            Log.Information("Applying pending database migrations...");
            if (args.Contains("--migrate-only") || builder.Configuration.GetValue<bool?>("Database:AutoMigrate") == true || app.Environment.IsDevelopment())
                await dbContext.Database.MigrateAsync();
            else if ((await dbContext.Database.GetPendingMigrationsAsync()).Any())
                throw new InvalidOperationException("Pending migrations: run the approved --migrate-only deployment step before starting production.");
            Log.Information("Database migrations applied successfully.");

            Log.Information("Seeding database default records...");
            var passwordHasher = services.GetRequiredService<LocalLeadAi.Application.Interfaces.IPasswordHasher>();
            if (app.Environment.IsDevelopment())
                await DbSeeder.SeedAsync(dbContext, passwordHasher);
            await CompanyUserSeeder.EnsureCompanyUsersAsync(dbContext, passwordHasher, builder.Configuration);
            Log.Information("Database seeded successfully.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "An error occurred while applying database migrations or seeding.");
            throw;
        }
    }

    if (args.Contains("--migrate-only")) return;
    if (args.Contains("--bootstrap-admin"))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_EMAIL")?.Trim().ToLowerInvariant();
        var password = Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || !System.Net.Mail.MailAddress.TryCreate(email, out _) || password?.Length < 16 || password == null)
            throw new InvalidOperationException("Set BOOTSTRAP_ADMIN_EMAIL and a password of at least 16 characters.");
        if (await db.Users.AnyAsync(u => u.Email == email || u.Role == LocalLeadAi.Domain.Enums.UserRole.Admin))
            throw new InvalidOperationException("An administrator or this email already exists; refusing to modify accounts.");
        var hasher = scope.ServiceProvider.GetRequiredService<LocalLeadAi.Application.Interfaces.IPasswordHasher>();
        db.Users.Add(new LocalLeadAi.Domain.Entities.User {
            Email = email, PasswordHash = hasher.HashPassword(password),
            FirstName = "Administrator", LastName = "", Role = LocalLeadAi.Domain.Enums.UserRole.Admin
        });
        await db.SaveChangesAsync();
        Log.Information("Initial production administrator created.");
        return;
    }

    app.MapHealthChecks("/health/live");
    app.MapGet("/health/ready", async (AppDbContext db) =>
        await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));

    // 8. Hangfire Dashboard (Prod-ready config, can be restricted by custom policy if needed)
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        DashboardTitle = "Local Lead AI - Background Jobs Dashboard"
    });

    app.MapControllers();

    // Configure Hangfire Recurring Lead Refresh Job (Daily)
    RecurringJob.AddOrUpdate<LocalLeadAi.Application.Interfaces.ILeadRefreshService>(
        "daily-lead-refresh",
        x => x.RefreshAllLeadsAsync(),
        Cron.Daily);

    using (var scheduleScope = app.Services.CreateScope())
    {
        var scheduledDiscovery = scheduleScope.ServiceProvider.GetRequiredService<LocalLeadAi.Application.Interfaces.IScheduledDiscoveryService>();
        var scheduleConfig = await scheduledDiscovery.GetConfigAsync();
        scheduledDiscovery.SyncRecurringJob(scheduleConfig);
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
