using System.Security.Claims;
using Hangfire;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

[Authorize,ApiController,Route("api/contact-batches")]
public class ContactBatchController(AppDbContext db, ContactBatchService batches, IBackgroundJobClient jobs) : ControllerBase
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id) ? id : Guid.Empty;
    private string Company => CompanyContext.ResolveCompany(User,Request);
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        if (Actor == Guid.Empty) return Unauthorized();
        var run = await batches.Read(Company);
        if (run == null) return Ok(new { run = (object?)null });
        var allowed = await CompanyContext.FilterLeads(db.Leads.AsNoTracking(),User,Request,Actor).Select(l => l.Id).ToListAsync();
        run.Items = run.Items.Where(i => allowed.Contains(i.LeadId)).ToArray();
        if (!User.IsInRole("Admin") && !CompanyContext.HasCompanyClaim(User) && run.ActorId != Actor) return Ok(new { run = (object?)null });
        return Ok(new { run, crmChanged = false, outreachSent = false });
    }
    [HttpPost]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("discovery")]
    public async Task<IActionResult> Start()
    {
        if (Actor == Guid.Empty) return Unauthorized();
        var ids = await CompanyContext.FilterLeads(db.Leads.AsNoTracking(),User,Request,Actor).OrderBy(l => l.Id).Select(l => l.Id).Take(1001).ToArrayAsync();
        if (ids.Length > 1000) return BadRequest(new { message = "This batch supports up to 1,000 accessible leads. No partial batch was started." });
        var run = await batches.Start(Company,Actor,!User.IsInRole("Admin") && !CompanyContext.HasCompanyClaim(User),ids,jobs);
        return Ok(new { run, crmChanged = false, outreachSent = false });
    }
}
