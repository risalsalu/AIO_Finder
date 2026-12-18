using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Hangfire;
using LocalLeadAi.Application.DTOs.Lead;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Domain.Interfaces;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public partial class LeadController : ControllerBase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBackgroundJobClient _backgroundJobs;

    private readonly LocalLeadAi.Infrastructure.Data.AppDbContext? _verificationDb;
    public LeadController(IUnitOfWork unitOfWork, IBackgroundJobClient backgroundJobs, LocalLeadAi.Infrastructure.Data.AppDbContext? verificationDb = null)
    {
        _unitOfWork = unitOfWork;
        _backgroundJobs = backgroundJobs;
        _verificationDb = verificationDb;
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Lead))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateLead([FromBody] CreateLeadRequest request)
    {
        var business = await _unitOfWork.Businesses.GetByIdAsync(request.BusinessId);
        if (business == null)
        {
            return NotFound("Business not found.");
        }

        // Check if lead already exists
        if (BusinessQuality.PermanentlyClosed(business.BusinessStatus)) return Conflict(new { message = "Permanently closed businesses cannot be imported." });
        var currentUserId = GetCurrentUserId();
        if (!currentUserId.HasValue) return Unauthorized();
        var company = CompanyContext.ResolveCompany(User, Request);
        var existing = await _unitOfWork.Leads.GetAsync(l => l.BusinessId == request.BusinessId && l.CompanySlug == company);
        if (existing.Count > 0)
        {
            return BadRequest("A lead for this business already exists in the CRM.");
        }

        var lead = new Lead
        {
            BusinessId = request.BusinessId,
            Status = LeadStatus.New,
            AssignedUserId = currentUserId,
            CompanySlug = company
        };

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "Created",
            Details = "Lead added to CRM from Discovery search.",
            PerformedByUserId = currentUserId
        };

        lead.Timelines.Add(timeline);

        await _unitOfWork.Leads.AddAsync(lead);
        await _unitOfWork.CompleteAsync();

        // Enqueue background website analysis using Hangfire!
        _backgroundJobs.Enqueue<IWebsiteAnalysisService>(x => x.AnalyzeWebsiteAsync(business.Id));

        return CreatedAtAction(nameof(GetLeadById), new { id = lead.Id }, lead);
    }

    [HttpPost("manual")]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Lead))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateManualLead([FromBody] CreateManualLeadRequest request)
    {
        var currentUserId = GetCurrentUserId();
        if (!currentUserId.HasValue) return Unauthorized();

        var company = CompanyContext.ResolveCompany(User, Request);
        var business = new Business
        {
            GooglePlaceId = $"manual:{company}:{Guid.NewGuid():N}",
            Name = request.Name.Trim(),
            Category = string.IsNullOrWhiteSpace(request.Category) ? "Client" : request.Category.Trim(),
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            Website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim(),
            Address = string.IsNullOrWhiteSpace(request.Address) ? "Manual entry" : request.Address.Trim(),
            City = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim(),
        };

        await _unitOfWork.Businesses.AddAsync(business);

        var reminderUtc = request.ReminderDate.HasValue
            ? (request.ReminderDate.Value.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.ReminderDate.Value, DateTimeKind.Utc)
                : request.ReminderDate.Value.ToUniversalTime())
            : (DateTime?)null;

        var lead = new Lead
        {
            BusinessId = business.Id,
            Business = business,
            Status = request.Status,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            Tags = string.IsNullOrWhiteSpace(request.Tags) ? null : request.Tags.Trim(),
            ReminderDate = reminderUtc,
            AssignedUserId = currentUserId,
            CompanySlug = company,
        };

        lead.Timelines.Add(new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "ManualCreated",
            Details = $"Client added manually with stage {request.Status}.",
            PerformedByUserId = currentUserId,
        });

        await _unitOfWork.Leads.AddAsync(lead);
        await _unitOfWork.CompleteAsync();

        if (!string.IsNullOrWhiteSpace(business.Website))
        {
            _backgroundJobs.Enqueue<IWebsiteAnalysisService>(x => x.AnalyzeWebsiteAsync(business.Id));
        }

        return CreatedAtAction(nameof(GetLeadById), new { id = lead.Id }, lead);
    }

    [HttpPut("{id}/details")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateDetails(Guid id, [FromBody] UpdateLeadDetailsRequest request)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        lead.Business.Name = request.Name.Trim();
        lead.Business.Category = string.IsNullOrWhiteSpace(request.Category) ? lead.Business.Category : request.Category.Trim();
        lead.Business.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        lead.Business.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        lead.Business.Website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();
        lead.Business.Address = string.IsNullOrWhiteSpace(request.Address) ? lead.Business.Address : request.Address.Trim();
        lead.Business.City = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        lead.Business.UpdatedAt = DateTime.UtcNow;
        lead.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.LeadTimelines.AddAsync(new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "DetailsUpdated",
            Details = "Client contact details updated.",
            PerformedByUserId = GetCurrentUserId(),
        });

        await _unitOfWork.CompleteAsync();
        return Ok(new { message = "Client details updated." });
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<Lead>))]
    public async Task<IActionResult> GetLeads(
        [FromQuery] LeadStatus? status,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] string? tag,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        if (page < 1 || pageSize < 1 || pageSize > 1000) return BadRequest("Invalid pagination.");
        var userId = GetCurrentUserId();
        if (!userId.HasValue) return Unauthorized();
        var isScopedToCompany = User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User);
        var company = isScopedToCompany ? CompanyContext.ResolveCompany(User, Request) : null;
        if (!isScopedToCompany) assignedUserId = userId;
        var skip = (page - 1) * pageSize;
        var leads = await _unitOfWork.Leads.GetPagedLeadsAsync(status, assignedUserId, tag, skip, pageSize, company);
        var totalCount = await _unitOfWork.Leads.GetLeadsCountAsync(status, assignedUserId, tag, company);

        Response.Headers["X-Pagination"] = JsonSerializer.Serialize(new
        {
            totalCount,
            page,
            pageSize,
            totalPages = (int)System.Math.Ceiling((double)totalCount / pageSize)
        });

        foreach (var lead in leads) await LoadContactVerification(lead.Business);
        return Ok(leads);
    }

    [HttpGet("summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboardSummary()
    {
        if (!GetCurrentUserId().HasValue) return Unauthorized();
        var userId = GetCurrentUserId()!.Value;
        var isScopedToCompany = User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User);
        var company = CompanyContext.ResolveCompany(User, Request);
        var allLeads = await _unitOfWork.Leads.GetAsync(l => isScopedToCompany ? l.CompanySlug == company : l.AssignedUserId == userId);
        var statusCounts = Enum.GetValues<LeadStatus>().ToDictionary(status => status, status => allLeads.Count(l => l.Status == status));

        // Compute dashboard metrics
        int totalLeadsCount = allLeads.Count;
        int newLeads = allLeads.Count(l => l.Status == LeadStatus.New);
        int contacted = allLeads.Count(l => l.Status == LeadStatus.Contacted);
        int meetings = allLeads.Count(l => l.Status == LeadStatus.MeetingScheduled);
        int proposals = allLeads.Count(l => l.Status == LeadStatus.ProposalSent);
        int clients = allLeads.Count(l => l.Status == LeadStatus.Won);

        return Ok(new
        {
            totalBusinesses = allLeads.Select(l => l.BusinessId).Distinct().Count(),
            totalLeads = totalLeadsCount,
            newLeads,
            contacted,
            meetings,
            proposals,
            clients,
            revenue = (double?)null, // Contract values are not recorded; revenue is unknown.
            pipelineCounts = statusCounts
        });
    }

    [HttpGet("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Lead))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLeadById(Guid id)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }
        await LoadContactVerification(lead.Business);
        return Ok(lead);
    }

    [HttpPut("{id}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateLeadStatusRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        var oldStatus = lead.Status;
        lead.Status = request.Status;
        lead.UpdatedAt = DateTime.UtcNow;

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "StatusChanged",
            Details = $"Pipeline status changed from '{oldStatus}' to '{request.Status}'.",
            PerformedByUserId = GetCurrentUserId()
        };

        await _unitOfWork.LeadTimelines.AddAsync(timeline);
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = "Status updated successfully." });
    }

    [HttpPut("{id}/notes")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateNotes(Guid id, [FromBody] UpdateLeadNotesRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        lead.Notes = request.Notes;
        lead.UpdatedAt = DateTime.UtcNow;

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "NoteAdded",
            Details = "Lead notes updated.",
            PerformedByUserId = GetCurrentUserId()
        };

        await _unitOfWork.LeadTimelines.AddAsync(timeline);
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = "Notes updated successfully." });
    }

    [HttpPut("{id}/tags")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTags(Guid id, [FromBody] UpdateLeadTagsRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        lead.Tags = request.Tags;
        lead.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.CompleteAsync();
        return Ok(new { message = "Tags updated successfully." });
    }

    [HttpPut("{id}/reminder")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetReminder(Guid id, [FromBody] SetReminderRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        // PostgreSQL timestamptz requires UTC; JSON with an explicit offset can
        // deserialize as Local even when this host's timezone itself is UTC.
        lead.ReminderDate = request.ReminderDate is { } reminder
            ? reminder.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(reminder, DateTimeKind.Utc)
                : reminder.ToUniversalTime()
            : null;
        lead.UpdatedAt = DateTime.UtcNow;

        var details = request.ReminderDate.HasValue 
            ? $"Follow-up reminder set for {request.ReminderDate.Value:yyyy-MM-dd HH:mm}."
            : "Follow-up reminder removed.";

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "ReminderSet",
            Details = details,
            PerformedByUserId = GetCurrentUserId()
        };

        await _unitOfWork.LeadTimelines.AddAsync(timeline);
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = "Reminder date updated." });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id}/assign")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> AssignUser(Guid id, [FromBody] AssignUserRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        if (request.AssignedUserId.HasValue && await _unitOfWork.Users.GetByIdAsync(request.AssignedUserId.Value) == null)
            return BadRequest("Assigned user not found.");
        lead.AssignedUserId = request.AssignedUserId;
        lead.UpdatedAt = DateTime.UtcNow;

        string details = "Lead unassigned.";
        if (request.AssignedUserId.HasValue)
        {
            var user = await _unitOfWork.Users.GetByIdAsync(request.AssignedUserId.Value);
            details = user != null ? $"Lead assigned to {user.FirstName} {user.LastName}." : "Lead assigned to user.";
        }

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "Assigned",
            Details = details,
            PerformedByUserId = GetCurrentUserId()
        };

        await _unitOfWork.LeadTimelines.AddAsync(timeline);
        await _unitOfWork.CompleteAsync();

        return Ok(new { message = "Lead assignment updated." });
    }

    [HttpPost("{id}/analyze")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> TriggerAnalysis(Guid id)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null || !CanAccessLead(lead))
        {
            return NotFound("Lead not found.");
        }

        if (lead.Business.IsDemo)
            return BadRequest(new { message = "This is a demo fixture. Live audits require a real business website." });

        // Trigger analysis
        _backgroundJobs.Enqueue<IWebsiteAnalysisService>(x => x.AnalyzeWebsiteAsync(lead.BusinessId));

        var timeline = new LeadTimeline
        {
            LeadId = lead.Id,
            ActionType = "AuditTriggered",
            Details = "Manual AI Website SEO and technical presence audit triggered.",
            PerformedByUserId = GetCurrentUserId()
        };

        await _unitOfWork.LeadTimelines.AddAsync(timeline);
        await _unitOfWork.CompleteAsync();

        return Accepted(new { message = "Analysis queued in background." });
    }

    [HttpGet("export")]
    public async Task<IActionResult> ExportLeads([FromQuery] string format = "csv", [FromQuery] LeadStatus? status = null,
        [FromQuery] string? category = null, [FromQuery] string? city = null, [FromQuery] string? website = null,
        [FromQuery] string? search = null)
    {
        if (!GetCurrentUserId().HasValue) return Unauthorized();
        format = format.Trim().ToLowerInvariant();
        if (!new[] { "csv", "excel", "xlsx", "json", "pdf" }.Contains(format)
            || (status.HasValue && !Enum.IsDefined(status.Value))
            || (website != null && website != "recorded" && website != "unrecorded"))
            return BadRequest(new { message = "Invalid export format or filter." });
        var userId = GetCurrentUserId()!.Value;
        var isScopedToCompany = User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User);
        var company = isScopedToCompany ? CompanyContext.ResolveCompany(User, Request) : null;
        var all = new List<Lead>();
        for (var skip = 0; ; skip += 1000)
        {
            var batch = await _unitOfWork.Leads.GetPagedLeadsAsync(status, isScopedToCompany ? null : userId, null, skip, 1000, company);
            all.AddRange(batch);
            if (batch.Count < 1000) break;
        }
        var leads = all.Where(l =>
            (string.IsNullOrWhiteSpace(category) || string.Equals(l.Business.Category?.Trim(), category.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(city) || string.Equals(l.Business.City?.Trim(), city.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (website == null || (website == "unrecorded") == string.IsNullOrWhiteSpace(l.Business.Website)) &&
            (string.IsNullOrWhiteSpace(search) || new[] { l.Business.Name, l.Business.Phone, l.Business.Email, l.Tags }
                .Any(value => value?.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) == true))).ToList();

        if (format.ToLower() == "json")
        {
            var options = new JsonSerializerOptions
            {
                ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
            };
            var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(leads, options));
            return File(jsonBytes, "application/json", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.json");
        }

        if (format.ToLower() == "excel" || format.ToLower() == "xlsx")
        {
            var data = leads.Select(l => new {
                LeadId = l.Id,
                BusinessName = l.Business.Name,
                PipelineStage = ExportStage(l.Status),
                Category = l.Business.Category,
                Subcategory = l.Business.Subcategory,
                Address = l.Business.Address,
                Street = l.Business.Street,
                Area = l.Business.Area,
                City = l.Business.City,
                District = l.Business.District,
                State = l.Business.State,
                Country = l.Business.Country,
                PostalCode = l.Business.PostalCode,
                Phone = l.Business.Phone,
                Website = l.Business.Website,
                Email = l.Business.Email,
                DetectedEmail = l.Business.WebsiteAnalysis?.DetectedEmail,
                Rating = l.Business.Rating,
                Reviews = l.Business.ReviewCount,
                Status = l.Business.BusinessStatus,
                PriceLevel = l.Business.PriceLevel,
                Accessibility = l.Business.AccessibilityInfo,
                OpportunityScore = l.Business.LeadScore?.FinalScore ?? 0,
                WebsiteQualityScore = l.Business.WebsiteAnalysis?.WebsiteQualityScore ?? 0,
                Tags = l.Tags,
                CreatedDate = l.CreatedAt.ToString("yyyy-MM-dd")
            }).ToList();

            var stream = new MemoryStream();
            MiniExcelLibs.MiniExcel.SaveAs(stream, data);
            stream.Position = 0;
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.xlsx");
        }

        if (format.ToLower() == "pdf")
        {
            using var document = new PdfSharp.Pdf.PdfDocument();
            var page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
            
            var fontTitle = new PdfSharp.Drawing.XFont("Arial", 14, PdfSharp.Drawing.XFontStyleEx.Bold);
            var fontHeader = new PdfSharp.Drawing.XFont("Arial", 8, PdfSharp.Drawing.XFontStyleEx.Bold);
            var fontBody = new PdfSharp.Drawing.XFont("Arial", 7, PdfSharp.Drawing.XFontStyleEx.Regular);

            gfx.DrawString("Local Lead AI - Outreach Leads Export Report", fontTitle, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(30, 40));
            gfx.DrawString($"Exported At: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC | Total Rows: {leads.Count()}", fontBody, PdfSharp.Drawing.XBrushes.Gray, new PdfSharp.Drawing.XPoint(30, 55));

            int y = 80;
            // Table headers
            gfx.DrawString("Business Name", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(30, y));
            gfx.DrawString("Category", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(160, y));
            gfx.DrawString("City", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(260, y));
            gfx.DrawString("Phone", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(320, y));
            gfx.DrawString("Website", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(400, y));
            gfx.DrawString("Stage", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(510, y));

            gfx.DrawLine(PdfSharp.Drawing.XPens.Black, 30, y + 4, 560, y + 4);
            y += 18;

            foreach (var lead in leads)
            {
                var nameStr = lead.Business.Name.Length > 28 ? lead.Business.Name.Substring(0, 26) + ".." : lead.Business.Name;
                var catStr = (lead.Business.Category ?? "").Length > 20 ? (lead.Business.Category ?? "").Substring(0, 18) + ".." : (lead.Business.Category ?? "");
                var cityStr = lead.Business.City ?? "";
                var phoneStr = lead.Business.Phone ?? "";
                var webStr = (lead.Business.Website ?? "").Length > 24 ? (lead.Business.Website ?? "").Substring(0, 22) + ".." : (lead.Business.Website ?? "");
                var scoreStr = ExportStage(lead.Status);

                gfx.DrawString(nameStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(30, y));
                gfx.DrawString(catStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(160, y));
                gfx.DrawString(cityStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(260, y));
                gfx.DrawString(phoneStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(320, y));
                gfx.DrawString(webStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(400, y));
                gfx.DrawString(scoreStr, fontBody, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(510, y));
                
                y += 14;
                if (y > 800)
                {
                    page = document.AddPage();
                    page.Size = PdfSharp.PageSize.A4;
                    gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page);
                    
                    y = 40;
                    gfx.DrawString("Local Lead AI - Outreach Leads Export Report (Cont.)", fontTitle, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(30, y));
                    y = 70;
                    gfx.DrawString("Business Name", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(30, y));
                    gfx.DrawString("Category", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(160, y));
                    gfx.DrawString("City", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(260, y));
                    gfx.DrawString("Phone", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(320, y));
                    gfx.DrawString("Website", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(400, y));
                    gfx.DrawString("Stage", fontHeader, PdfSharp.Drawing.XBrushes.Black, new PdfSharp.Drawing.XPoint(510, y));
                    gfx.DrawLine(PdfSharp.Drawing.XPens.Black, 30, y + 4, 560, y + 4);
                    y += 18;
                }
            }

            using var stream = new MemoryStream();
            document.Save(stream);
            return File(stream.ToArray(), "application/pdf", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.pdf");
        }

        // Default: CSV Exporter
        var csv = new StringBuilder();
        csv.AppendLine("LeadId,BusinessName,Category,Subcategory,Address,Street,Area,City,District,State,Country,PostalCode,Phone,Website,Email,DetectedEmail,Rating,Reviews,Status,OpportunityScore,WebsiteQualityScore,Tags,CreatedDate,PipelineStage");
        foreach (var lead in leads)
        {
            var rating = lead.Business.Rating;
            var reviews = lead.Business.ReviewCount;
            var qualityScore = lead.Business.WebsiteAnalysis?.WebsiteQualityScore ?? 0;
            var leadScore = lead.Business.LeadScore?.FinalScore ?? 0;
            var email = lead.Business.Email ?? lead.Business.WebsiteAnalysis?.DetectedEmail ?? "";

            var businessName = $"\"{lead.Business.Name.Replace("\"", "\"\"")}\"";
            var categoryValue = lead.Business.Category ?? "";
            var subcat = lead.Business.Subcategory ?? "";
            var address = $"\"{lead.Business.Address?.Replace("\"", "\"\"") ?? ""}\"";
            var street = $"\"{lead.Business.Street?.Replace("\"", "\"\"") ?? ""}\"";
            var area = $"\"{lead.Business.Area?.Replace("\"", "\"\"") ?? ""}\"";
            var cityValue = lead.Business.City ?? "";
            var district = lead.Business.District ?? "";
            var state = lead.Business.State ?? "";
            var country = lead.Business.Country ?? "";
            var zip = lead.Business.PostalCode ?? "";
            var phone = lead.Business.Phone ?? "";
            var websiteValue = lead.Business.Website ?? "";
            var businessStatus = lead.Business.BusinessStatus ?? "";
            var tags = lead.Tags ?? "";

            csv.AppendLine($"{lead.Id},{businessName},{CsvCell(categoryValue)},{CsvCell(subcat)},{address},{street},{area},{CsvCell(cityValue)},{CsvCell(district)},{CsvCell(state)},{CsvCell(country)},{zip},{phone},{CsvCell(websiteValue)},{CsvCell(lead.Business.Email)},{CsvCell(email)},{rating},{reviews},{businessStatus},{leadScore},{qualityScore},{CsvCell(tags)},{lead.CreatedAt:yyyy-MM-dd},{ExportStage(lead.Status)}");
        }

        var csvBytes = Encoding.UTF8.GetBytes(csv.ToString());
        return File(csvBytes, "text/csv", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    private static string CsvCell(string? value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
    private static string ExportStage(LeadStatus status) => status switch
    {
        LeadStatus.New => "New Lead", LeadStatus.FollowUp => "Follow Up",
        LeadStatus.MeetingScheduled => "Meeting Scheduled", LeadStatus.ProposalSent => "Proposal Sent",
        _ => status.ToString()
    };

    private bool CanAccessLead(Lead lead) => CompanyContext.CanAccessLead(lead, User, Request, GetCurrentUserId());

    private Guid? GetCurrentUserId()
    {
        var claimVal = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
            ?? User.FindFirst("sub")?.Value;
        
        if (Guid.TryParse(claimVal, out var parsedGuid))
        {
            return parsedGuid;
        }
        return null;
    }
}
