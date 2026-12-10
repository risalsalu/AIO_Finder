using Microsoft.EntityFrameworkCore;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<WebsiteAnalysis> WebsiteAnalyses => Set<WebsiteAnalysis>();
    public DbSet<LeadScore> LeadScores => Set<LeadScore>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadTimeline> LeadTimelines => Set<LeadTimeline>();
    public DbSet<SearchHistory> SearchHistories => Set<SearchHistory>();
    public DbSet<LocationHistory> LocationHistories => Set<LocationHistory>();
    public DbSet<ApiCache> ApiCaches => Set<ApiCache>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // User
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();
            entity.Property(e => e.Email).HasMaxLength(150).IsRequired();
            entity.Property(e => e.FirstName).HasMaxLength(100).IsRequired();
            entity.Property(e => e.LastName).HasMaxLength(100).IsRequired();
            entity.Property(e => e.PasswordHash).IsRequired();
            entity.Property(e => e.Role).HasConversion<int>().IsRequired();
            entity.Property(e => e.CompanySlug).HasMaxLength(50);
            entity.HasIndex(e => e.CompanySlug);
        });

        // RefreshToken
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Token).HasMaxLength(500).IsRequired();
            entity.Property(e => e.IsRevoked).IsConcurrencyToken();
            entity.HasOne(e => e.User)
                  .WithMany(u => u.RefreshTokens)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Business
        modelBuilder.Entity<Business>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.GooglePlaceId).IsUnique();
            entity.HasIndex(e => e.Category);
            entity.Property(e => e.Name).HasMaxLength(250).IsRequired();
            entity.Property(e => e.Address).HasMaxLength(500);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.Website).HasMaxLength(500);
            entity.Property(e => e.Email).HasMaxLength(150);
            entity.Property(e => e.Category).HasMaxLength(100);
            entity.Property(e => e.BusinessStatus).HasMaxLength(100);
            entity.Property(e => e.Street).HasMaxLength(250);
            entity.Property(e => e.Area).HasMaxLength(150);
            entity.Property(e => e.City).HasMaxLength(150);
            entity.Property(e => e.District).HasMaxLength(150);
            entity.Property(e => e.State).HasMaxLength(150);
            entity.Property(e => e.Country).HasMaxLength(150);
            entity.Property(e => e.PostalCode).HasMaxLength(50);
            entity.Property(e => e.Subcategory).HasMaxLength(100);
            entity.Property(e => e.PriceLevel).HasMaxLength(50);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.AccessibilityInfo).HasMaxLength(500);

            entity.HasIndex(e => e.City);
            entity.HasIndex(e => e.PostalCode);
            entity.HasIndex(e => e.Name);
            entity.HasIndex(e => new { e.Latitude, e.Longitude });
        });

        // WebsiteAnalysis (One-to-One with Business)
        modelBuilder.Entity<WebsiteAnalysis>(entity =>
        {
            entity.HasKey(e => e.BusinessId);
            
            entity.HasOne(e => e.Business)
                  .WithOne(b => b.WebsiteAnalysis)
                  .HasForeignKey<WebsiteAnalysis>(e => e.BusinessId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.Property(e => e.ContactFormUrl).HasMaxLength(500);
            entity.Property(e => e.DetectedEmail).HasMaxLength(150);
            entity.Property(e => e.WhatsAppNumber).HasMaxLength(50);
            entity.Property(e => e.FaviconUrl).HasMaxLength(500);
            entity.Property(e => e.DetectedTechStack).HasMaxLength(250);
        });

        // LeadScore (One-to-One with Business)
        modelBuilder.Entity<LeadScore>(entity =>
        {
            entity.HasKey(e => e.BusinessId);

            entity.HasOne(e => e.Business)
                  .WithOne(b => b.LeadScore)
                  .HasForeignKey<LeadScore>(e => e.BusinessId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.FinalScore);
            if (Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                entity.Property(e => e.ScoringDetails).HasColumnType("jsonb").IsRequired();
            }
            else
            {
                entity.Property(e => e.ScoringDetails).IsRequired();
            }
        });

        // Lead
        modelBuilder.Entity<Lead>(entity =>
        {
            entity.HasKey(e => e.Id);
            
            entity.HasOne(e => e.Business)
                  .WithMany()
                  .HasForeignKey(e => e.BusinessId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.AssignedUser)
                  .WithMany(u => u.AssignedLeads)
                  .HasForeignKey(e => e.AssignedUserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.AssignedUserId);
            entity.Property(e => e.Status).HasConversion<int>().IsRequired();
            entity.Property(e => e.Tags).HasMaxLength(500);
            entity.Property(e => e.CompanySlug).HasMaxLength(50).HasDefaultValue(CompanyCatalog.Neoriz).IsRequired();
            entity.HasIndex(e => e.CompanySlug);
        });

        // LeadTimeline
        modelBuilder.Entity<LeadTimeline>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.HasOne(e => e.Lead)
                  .WithMany(l => l.Timelines)
                  .HasForeignKey(e => e.LeadId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.PerformedByUser)
                  .WithMany()
                  .HasForeignKey(e => e.PerformedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.Property(e => e.ActionType).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Details).HasMaxLength(1000).IsRequired();
        });

        // SearchHistory
        modelBuilder.Entity<SearchHistory>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Category).HasMaxLength(100).IsRequired();
            entity.HasOne(e => e.User)
                  .WithMany(u => u.SearchHistories)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.UserId);
            entity.Property(e => e.CompanySlug).HasMaxLength(50).HasDefaultValue(CompanyCatalog.Neoriz).IsRequired();
            entity.HasIndex(e => e.CompanySlug);
        });

        // LocationHistory
        modelBuilder.Entity<LocationHistory>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.UserId);
            entity.Property(e => e.City).HasMaxLength(150);
            entity.Property(e => e.State).HasMaxLength(150);
            entity.Property(e => e.Country).HasMaxLength(150);
            entity.Property(e => e.PostalCode).HasMaxLength(50);
            entity.Property(e => e.CompanySlug).HasMaxLength(50).HasDefaultValue(CompanyCatalog.Neoriz).IsRequired();
            entity.HasIndex(e => e.CompanySlug);
        });

        // ApiCache
        modelBuilder.Entity<ApiCache>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CacheKey).IsUnique();
            entity.Property(e => e.CacheKey).HasMaxLength(250).IsRequired();
            entity.Property(e => e.ResponseJson).IsRequired();
        });
    }
}
