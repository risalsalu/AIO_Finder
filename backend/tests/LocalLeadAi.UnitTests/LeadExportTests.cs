using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace LocalLeadAi.UnitTests;

public class LeadExportTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static LeadController Controller(AppDbContext db)
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim("company", "neoriz") }, "test"));
        http.Request.Headers["X-Company-Id"] = "neoriz";
        return new(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>()) { ControllerContext = new() { HttpContext = http } };
    }
    private static Lead Row(string name, string company = "neoriz", LeadStatus status = LeadStatus.New, string category = "Furniture", string city = "Kannur", string? website = null) => new()
    {
        CompanySlug = company, Status = status, Tags = "checked, prospect",
        Business = new() { Name = name, Category = category, City = city, Website = website, Phone = "09876543210" }
    };

    [Theory]
    [InlineData("json")]
    [InlineData("csv")]
    [InlineData("excel")]
    public async Task CombinedFiltersApplyBeforeEveryExportAndKeepCompanyScope(string format)
    {
        using var db = Db();
        db.Leads.AddRange(Row("Selected"), Row("Other company", "emblingo"), Row("Wrong stage", status: LeadStatus.Lost),
            Row("Wrong category", category: "Institute"), Row("Wrong city", city: "Kochi"), Row("Has website", website: "https://example.com"), Row("Wrong search"));
        await db.SaveChangesAsync();
        var result = Assert.IsType<FileContentResult>(await Controller(db).ExportLeads(format, LeadStatus.New, " furniture ", "KANNUR", "unrecorded", "selected"));
        if (format == "excel")
        {
            using var stream = new MemoryStream(result.FileContents);
            var rows = MiniExcelLibs.MiniExcel.Query(stream, useHeaderRow: true).Cast<IDictionary<string, object>>().ToList();
            var row = Assert.Single(rows);
            Assert.Equal("Selected", row["BusinessName"]);
            Assert.Equal("New Lead", row["PipelineStage"]);
        }
        else
        {
            var text = Encoding.UTF8.GetString(result.FileContents);
            Assert.Contains("Selected", text);
            Assert.DoesNotContain("Other company", text);
            Assert.DoesNotContain("Wrong", text);
            Assert.DoesNotContain("Has website", text);
            if (format == "csv") { Assert.Contains("PipelineStage", text); Assert.Contains("\"checked, prospect\"", text); }
        }
    }

    [Fact]
    public async Task ExportDoesNotSilentlyTruncateAtOneThousandAndCanSelectLostWithWebsite()
    {
        using var db = Db();
        db.Leads.AddRange(Enumerable.Range(0, 1003).Select(i => Row("Lead " + i)));
        db.Leads.Add(Row("Lost client", status: LeadStatus.Lost, website: "https://example.com"));
        await db.SaveChangesAsync();
        var controller = Controller(db);
        var all = Assert.IsType<FileContentResult>(await controller.ExportLeads("json"));
        using var json = JsonDocument.Parse(all.FileContents);
        Assert.Equal(1004, json.RootElement.GetArrayLength());
        var lost = Assert.IsType<FileContentResult>(await controller.ExportLeads("csv", LeadStatus.Lost, website: "recorded"));
        Assert.Contains("Lost client", Encoding.UTF8.GetString(lost.FileContents));
        var empty = Assert.IsType<FileContentResult>(await controller.ExportLeads("json", category: "Missing"));
        Assert.Equal("[]", Encoding.UTF8.GetString(empty.FileContents));
        Assert.IsType<BadRequestObjectResult>(await controller.ExportLeads("csv", (LeadStatus)99));
        Assert.IsType<BadRequestObjectResult>(await controller.ExportLeads("csv", website: "absent-confirmed"));
    }
}
