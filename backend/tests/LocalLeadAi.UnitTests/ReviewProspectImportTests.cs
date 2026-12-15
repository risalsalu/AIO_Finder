using System.Security.Claims;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.UnitTests;

public class ReviewProspectImportTests
{
    [Fact]
    public async Task ProspectImportSkipsDuplicatesAndWebsitesAndDoesNotClaimVerification()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Business Make(int n, string phone) => new() { Name = $"Sample Stay {n}", Category = "guest_house", City = "Kochi", State = "Kerala", Country = "India", Phone = phone, GooglePlaceId = $"osm-node-{80000+n}" };
        var original = Make(1,"+919876543210");
        var prior = new Lead { Business = original, BusinessId = original.Id, CompanySlug = "neoriz", Notes = "Keep my existing notes", Tags = "existing" };
        var fresh = Make(2,"+919876543211");
        var duplicatePhone = Make(3,"+919876543210");
        var withWebsite = Make(4,"+919876543212"); withWebsite.Website = "https://example.com";
        var unknownSource = Make(5,"+919876543213"); unknownSource.GooglePlaceId = "manual:unknown";
        db.Leads.Add(prior); db.Businesses.AddRange(fresh,duplicatePhone,withWebsite,unknownSource); await db.SaveChangesAsync();
        var controller = new ReviewProspectImportController(db) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Guid.NewGuid().ToString()),new Claim(ClaimTypes.Role,"Admin")],"test")) } } };
        var result = await controller.Import(new([original.Id,fresh.Id,duplicatePhone.Id,withWebsite.Id,unknownSource.Id]));
        Assert.IsType<OkObjectResult>(result);
        var leads = await db.Leads.ToListAsync(); Assert.Equal(2,leads.Count);
        var added = leads.Single(l => l.BusinessId == fresh.Id);
        Assert.Contains("needs-verification",added.Tags);
        Assert.Contains("NOT confirmed",added.Notes);
        Assert.Equal(LocalLeadAi.Domain.Enums.LeadStatus.New,added.Status);
        Assert.Equal("Keep my existing notes",prior.Notes); Assert.Equal("existing",prior.Tags);
        Assert.Empty(db.ApiCaches);
    }
}
