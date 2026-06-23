using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Infrastructure.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext context, IPasswordHasher passwordHasher)
    {
        // 1. Seed Users
        if (!await context.Users.AnyAsync())
        {
            var adminUser = new User
            {
                Id = Guid.Parse("7a4cf72d-41a6-444a-b505-1a3b9ee9aa1c"),
                Email = "admin@localleadai.com",
                PasswordHash = passwordHasher.HashPassword("AdminPass123!"),
                FirstName = "Admin",
                LastName = "User",
                Role = UserRole.Admin,
                CreatedAt = DateTime.UtcNow
            };

            var regularUser = new User
            {
                Id = Guid.Parse("b0d62d45-6677-4df3-8cb4-2db24c7f1a3e"),
                Email = "user@localleadai.com",
                PasswordHash = passwordHasher.HashPassword("UserPass123!"),
                FirstName = "Regular",
                LastName = "User",
                Role = UserRole.User,
                CreatedAt = DateTime.UtcNow
            };

            await context.Users.AddRangeAsync(adminUser, regularUser);
            await context.SaveChangesAsync();

            // 2. Seed Businesses
            var businesses = new List<Business>
            {
                new Business
                {
                    Id = Guid.Parse("a5180f9e-c852-47cc-9e67-d3eb97c11f71"),
                    GooglePlaceId = "chicago-coffee-roasters-1",
                    Name = "Chicago Coffee Roasters",
                    Address = "123 S Dearborn St, Chicago, IL 60603",
                    Phone = "+1 312-555-0199",
                    Website = "https://chicagocoffeeroasters-fake.com",
                    Email = "info@chicagocoffeeroasters-fake.com",
                    Rating = 4.7,
                    ReviewCount = 312,
                    OpeningHours = "Mo-Fr 07:00-18:00; Sa-Su 08:00-16:00",
                    Latitude = 41.8781,
                    Longitude = -87.6298,
                    GoogleMapsUrl = "https://maps.google.com/?q=Chicago+Coffee+Roasters",
                    Category = "cafe",
                    CreatedAt = DateTime.UtcNow.AddDays(-10),
                    SocialLinks = "https://facebook.com/chicagocoffeeroasters;https://instagram.com/chicagocoffeeroasters"
                },
                new Business
                {
                    Id = Guid.Parse("df6655c6-b52b-47e2-a08b-be7e0e7a2b99"),
                    GooglePlaceId = "west-loop-dental-2",
                    Name = "West Loop Dental Group",
                    Address = "850 W Madison St, Chicago, IL 60607",
                    Phone = "+1 312-555-0144",
                    Website = "", // Missing website to highlight seo audit opportunity!
                    Email = null,
                    Rating = 4.2,
                    ReviewCount = 89,
                    OpeningHours = "Mo-Th 09:00-17:00; Fr 09:00-14:00",
                    Latitude = 41.8820,
                    Longitude = -87.6490,
                    GoogleMapsUrl = "https://maps.google.com/?q=West+Loop+Dental+Group",
                    Category = "clinic",
                    CreatedAt = DateTime.UtcNow.AddDays(-9)
                },
                new Business
                {
                    Id = Guid.Parse("f932e65c-619f-4318-971c-7cb884b2e88a"),
                    GooglePlaceId = "loop-fitness-3",
                    Name = "Loop Gym & Fitness",
                    Address = "200 N LaSalle St, Chicago, IL 60601",
                    Phone = "+1 312-555-0188",
                    Website = "http://loopfitness-fake-http.com", // Non-HTTPS website!
                    Email = "membership@loopfitness-fake.com",
                    Rating = 3.9,
                    ReviewCount = 142,
                    OpeningHours = "Mo-Su 05:00-23:00",
                    Latitude = 41.8855,
                    Longitude = -87.6322,
                    GoogleMapsUrl = "https://maps.google.com/?q=Loop+Gym+Fitness",
                    Category = "gym",
                    CreatedAt = DateTime.UtcNow.AddDays(-8),
                    SocialLinks = "https://facebook.com/loopfitness"
                },
                new Business
                {
                    Id = Guid.Parse("182390ff-4e94-4d89-9801-b847119bc9e5"),
                    GooglePlaceId = "chicago-art-hotel-4",
                    Name = "The Art Hotel Chicago",
                    Address = "111 E Wacker Dr, Chicago, IL 60601",
                    Phone = "+1 312-555-0211",
                    Website = "https://arthotelchicago-fake.com",
                    Email = "stay@arthotelchicago-fake.com",
                    Rating = 4.8,
                    ReviewCount = 1024,
                    OpeningHours = "24/7",
                    Latitude = 41.8882,
                    Longitude = -87.6241,
                    GoogleMapsUrl = "https://maps.google.com/?q=The+Art+Hotel+Chicago",
                    Category = "hotel",
                    CreatedAt = DateTime.UtcNow.AddDays(-7),
                    SocialLinks = "https://instagram.com/arthotelchicago;https://twitter.com/arthotelchicago"
                },
                new Business
                {
                    Id = Guid.Parse("962130ff-a0ff-4d1a-be1e-7cb318bcde72"),
                    GooglePlaceId = "downtown-salon-5",
                    Name = "Downtown Hair & Beauty Salon",
                    Address = "333 N Michigan Ave, Chicago, IL 60601",
                    Phone = "+1 312-555-0322",
                    Website = "https://downtownsalonchicago-fake.com",
                    Email = "booking@downtownsalonchicago-fake.com",
                    Rating = 4.5,
                    ReviewCount = 76,
                    OpeningHours = "Tu-Sa 10:00-19:00",
                    Latitude = 41.8860,
                    Longitude = -87.6248,
                    GoogleMapsUrl = "https://maps.google.com/?q=Downtown+Hair+Beauty+Salon",
                    Category = "salon",
                    CreatedAt = DateTime.UtcNow.AddDays(-6)
                }
            };

            await context.Businesses.AddRangeAsync(businesses);
            await context.SaveChangesAsync();

            // 3. Seed WebsiteAnalyses & LeadScores
            var analysis1 = new WebsiteAnalysis
            {
                BusinessId = businesses[0].Id,
                HasHttps = true,
                HasSsl = true,
                MobileFriendly = true,
                Responsive = true,
                PageSpeedScore = 85.0,
                ContactFormUrl = "https://chicagocoffeeroasters-fake.com/contact",
                DetectedEmail = "hello@chicagocoffeeroasters-fake.com",
                WhatsAppNumber = "+13125550199",
                SocialLinks = "https://facebook.com/chicagocoffeeroasters;https://instagram.com/chicagocoffeeroasters",
                SeoTitle = "Chicago Coffee Roasters | Premium Small-Batch Coffee",
                SeoDescription = "Visit Chicago Coffee Roasters for fresh roasted artisan coffee, espresso drinks, pastries, and a cozy atmosphere in downtown Chicago.",
                FaviconUrl = "https://chicagocoffeeroasters-fake.com/favicon.ico",
                DetectedTechStack = "WordPress;WooCommerce;Google Analytics",
                WebsiteQualityScore = 82.5,
                AnalyzedAt = DateTime.UtcNow.AddDays(-5)
            };

            var score1 = new LeadScore
            {
                BusinessId = businesses[0].Id,
                FinalScore = 45.0,
                ScoringDetails = "{\"WebsiteQuality\":82.5,\"SocialPresence\":20,\"SslSecured\":15,\"MobileFriendly\":10,\"OverallNeed\":\"Low priority: site is in good shape.\"}",
                CalculatedAt = DateTime.UtcNow.AddDays(-5)
            };

            var analysis3 = new WebsiteAnalysis
            {
                BusinessId = businesses[2].Id,
                HasHttps = false, // Security gap!
                HasSsl = false,   // Security gap!
                MobileFriendly = true,
                Responsive = false, // Layout issues!
                PageSpeedScore = 42.0, // Slow website!
                ContactFormUrl = null,
                DetectedEmail = "info@loopfitness-fake.com",
                WhatsAppNumber = null,
                SocialLinks = "https://facebook.com/loopfitness",
                SeoTitle = "Gym",
                SeoDescription = "Gym site.",
                FaviconUrl = null,
                DetectedTechStack = "Pure HTML;jQuery",
                WebsiteQualityScore = 35.0,
                AnalyzedAt = DateTime.UtcNow.AddDays(-4)
            };

            var score3 = new LeadScore
            {
                BusinessId = businesses[2].Id,
                FinalScore = 85.0, // High priority need!
                ScoringDetails = "{\"WebsiteQuality\":35.0,\"SocialPresence\":10,\"SslSecured\":0,\"MobileFriendly\":0,\"OverallNeed\":\"High priority: missing SSL, slow speed, unresponsive layout.\"}",
                CalculatedAt = DateTime.UtcNow.AddDays(-4)
            };

            await context.WebsiteAnalyses.AddRangeAsync(analysis1, analysis3);
            await context.LeadScores.AddRangeAsync(score1, score3);
            await context.SaveChangesAsync();

            // 4. Seed Leads & Timeline
            var lead1 = new Lead
            {
                Id = Guid.Parse("44111222-3333-4444-5555-666677778888"),
                BusinessId = businesses[0].Id,
                Status = LeadStatus.ProposalSent,
                Notes = "Sent a SEO service proposal offering WordPress speed improvements.",
                Tags = "proposal;seo;coffee-shop",
                ReminderDate = DateTime.UtcNow.AddDays(2),
                AssignedUserId = adminUser.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-5)
            };

            var lead2 = new Lead
            {
                Id = Guid.Parse("55222333-4444-5555-6666-777788889999"),
                BusinessId = businesses[1].Id,
                Status = LeadStatus.New,
                Notes = "Missing a website entirely. Perfect prospect for custom static site development.",
                Tags = "no-website;clinic;dental",
                ReminderDate = DateTime.UtcNow.AddDays(5),
                AssignedUserId = adminUser.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-4)
            };

            var lead3 = new Lead
            {
                Id = Guid.Parse("66333444-5555-6666-7777-888899990000"),
                BusinessId = businesses[2].Id,
                Status = LeadStatus.Contacted,
                Notes = "Emailed them about fixing their SSL certificate security error and improving load speed.",
                Tags = "security-issues;gym;email-outreach",
                ReminderDate = DateTime.UtcNow.AddDays(1),
                AssignedUserId = regularUser.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-3)
            };

            await context.Leads.AddRangeAsync(lead1, lead2, lead3);
            await context.SaveChangesAsync();

            // 5. Seed Timeline Events
            var timelines = new List<LeadTimeline>
            {
                new LeadTimeline
                {
                    LeadId = lead1.Id,
                    ActionType = "Created",
                    Details = "Lead added from search results.",
                    PerformedByUserId = adminUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-5)
                },
                new LeadTimeline
                {
                    LeadId = lead1.Id,
                    ActionType = "StatusChanged",
                    Details = "Pipeline status updated from 'New' to 'Contacted'.",
                    PerformedByUserId = adminUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-4)
                },
                new LeadTimeline
                {
                    LeadId = lead1.Id,
                    ActionType = "StatusChanged",
                    Details = "Pipeline status updated from 'Contacted' to 'ProposalSent'.",
                    PerformedByUserId = adminUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-2)
                },
                new LeadTimeline
                {
                    LeadId = lead2.Id,
                    ActionType = "Created",
                    Details = "Lead added manually due to website absence.",
                    PerformedByUserId = adminUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-4)
                },
                new LeadTimeline
                {
                    LeadId = lead3.Id,
                    ActionType = "Created",
                    Details = "Lead added from discovery.",
                    PerformedByUserId = regularUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-3)
                },
                new LeadTimeline
                {
                    LeadId = lead3.Id,
                    ActionType = "StatusChanged",
                    Details = "Pipeline status updated from 'New' to 'Contacted'.",
                    PerformedByUserId = regularUser.Id,
                    CreatedAt = DateTime.UtcNow.AddDays(-3)
                }
            };

            await context.LeadTimelines.AddRangeAsync(timelines);
            await context.SaveChangesAsync();
        }
    }
}
