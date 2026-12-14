using System.Security.Claims;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;

namespace LocalLeadAi.UnitTests;

public class ClientImportTests
{
    private static ClientImportController Controller(AppDbContext db)
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim("company", "neoriz")], "test"));
        http.Request.Headers["X-Company-Id"] = "neoriz";
        return new(db) { ControllerContext = new ControllerContext { HttpContext = http } };
    }
    private static IFormFile Workbook(object rows)
    {
        var stream = new MemoryStream(); MiniExcel.SaveAs(stream, rows); stream.Position = 0;
        return new FormFile(stream, 0, stream.Length, "file", "clients.xlsx");
    }
    [Fact]
    public async Task InvalidRowRejectsEntireWorkbook()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var result = await Controller(db).Import(Workbook(new[] {
            new { Name = "Valid Client", Phone = "9847011111", Email = "" },
            new { Name = "Invalid Client", Phone = "", Email = "bad-email" }
        }));
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(db.Leads);
    }
    [Fact]
    public async Task ImportCreatesCompanyClientsAndSkipsRepeatedWorkbook()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var controller = Controller(db);
        var rows = new[] { new { Name = "New Client", Phone = "9847011111", Email = "", Status = "Follow Up" } };
        Assert.IsType<OkObjectResult>(await controller.Import(Workbook(rows)));
        Assert.IsType<OkObjectResult>(await controller.Import(Workbook(rows)));
        var lead = Assert.Single(db.Leads);
        Assert.Equal("neoriz", lead.CompanySlug);
        Assert.Equal(LocalLeadAi.Domain.Enums.LeadStatus.FollowUp, lead.Status);
        Assert.Single(db.LeadTimelines);
    }
}
