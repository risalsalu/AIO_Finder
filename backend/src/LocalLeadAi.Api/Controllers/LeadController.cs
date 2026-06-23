using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Hangfire;
using LocalLeadAi.Application.DTOs.Lead;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Domain.Interfaces;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class LeadController : ControllerBase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBackgroundJobClient _backgroundJobs;

    public LeadController(IUnitOfWork unitOfWork, IBackgroundJobClient backgroundJobs)
    {
        _unitOfWork = unitOfWork;
        _backgroundJobs = backgroundJobs;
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
        var existing = await _unitOfWork.Leads.GetAsync(l => l.BusinessId == request.BusinessId);
        if (existing.Count > 0)
        {
            return BadRequest("A lead for this business already exists in the CRM.");
        }

        var currentUserId = GetCurrentUserId();

        var lead = new Lead
        {
            BusinessId = request.BusinessId,
            Status = LeadStatus.New,
            AssignedUserId = currentUserId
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

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<Lead>))]
    public async Task<IActionResult> GetLeads(
        [FromQuery] LeadStatus? status,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] string? tag,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var skip = (page - 1) * pageSize;
        var leads = await _unitOfWork.Leads.GetPagedLeadsAsync(status, assignedUserId, tag, skip, pageSize);
        var totalCount = await _unitOfWork.Leads.GetLeadsCountAsync(status, assignedUserId, tag);

        Response.Headers.Add("X-Pagination", JsonSerializer.Serialize(new
        {
            totalCount,
            page,
            pageSize,
            totalPages = (int)System.Math.Ceiling((double)totalCount / pageSize)
        }));

        return Ok(leads);
    }

    [HttpGet("summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboardSummary()
    {
        var statusCounts = await _unitOfWork.Leads.GetLeadCountByStatusAsync();
        var totalBusinesses = await _unitOfWork.Businesses.ListAllAsync();
        var allLeads = await _unitOfWork.Leads.ListAllAsync();

        // Compute dashboard metrics
        int totalLeadsCount = allLeads.Count;
        int newLeads = allLeads.Count(l => l.Status == LeadStatus.New);
        int contacted = allLeads.Count(l => l.Status == LeadStatus.Contacted);
        int meetings = allLeads.Count(l => l.Status == LeadStatus.MeetingScheduled);
        int proposals = allLeads.Count(l => l.Status == LeadStatus.ProposalSent);
        int clients = allLeads.Count(l => l.Status == LeadStatus.Won);

        // Simple revenue projection: assume each Won lead is worth $1500, ProposalSent is worth $500 potential
        double projectedRevenue = (clients * 1500.0) + (proposals * 500.0);

        return Ok(new
        {
            totalBusinesses = totalBusinesses.Count,
            totalLeads = totalLeadsCount,
            newLeads,
            contacted,
            meetings,
            proposals,
            clients,
            revenue = projectedRevenue,
            pipelineCounts = statusCounts
        });
    }

    [HttpGet("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Lead))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLeadById(Guid id)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null)
        {
            return NotFound("Lead not found.");
        }
        return Ok(lead);
    }

    [HttpPut("{id}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateLeadStatusRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null)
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
        if (lead == null)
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
        if (lead == null)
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
        if (lead == null)
        {
            return NotFound("Lead not found.");
        }

        lead.ReminderDate = request.ReminderDate;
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

    [HttpPut("{id}/assign")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> AssignUser(Guid id, [FromBody] AssignUserRequest request)
    {
        var lead = await _unitOfWork.Leads.GetByIdAsync(id);
        if (lead == null)
        {
            return NotFound("Lead not found.");
        }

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
        if (lead == null)
        {
            return NotFound("Lead not found.");
        }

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
    public async Task<IActionResult> ExportLeads([FromQuery] string format = "csv")
    {
        var leads = await _unitOfWork.Leads.GetPagedLeadsAsync(null, null, null, 0, 1000);

        if (format.ToLower() == "json")
        {
            var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(leads));
            return File(jsonBytes, "application/json", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.json");
        }

        // Default: CSV Exporter
        var csv = new StringBuilder();
        csv.AppendLine("LeadId,BusinessName,Category,Rating,Phone,Website,Email,DetectedEmail,QualityScore,LeadScore,Status,Tags,CreatedDate");
        foreach (var lead in leads)
        {
            var rating = lead.Business.Rating;
            var qualityScore = lead.Business.WebsiteAnalysis?.WebsiteQualityScore ?? 0;
            var leadScore = lead.Business.LeadScore?.FinalScore ?? 0;
            var email = lead.Business.Email ?? lead.Business.WebsiteAnalysis?.DetectedEmail ?? "";

            var businessName = $"\"{lead.Business.Name.Replace("\"", "\"\"")}\"";
            var category = lead.Business.Category ?? "";
            var phone = lead.Business.Phone ?? "";
            var website = lead.Business.Website ?? "";
            var tags = lead.Tags ?? "";

            csv.AppendLine($"{lead.Id},{businessName},{category},{rating},{phone},{website},{lead.Business.Email},{email},{qualityScore},{leadScore},{lead.Status},{tags},{lead.CreatedAt:yyyy-MM-dd}");
        }

        var csvBytes = Encoding.UTF8.GetBytes(csv.ToString());
        return File(csvBytes, "text/csv", $"localleadai_leads_{DateTime.UtcNow:yyyyMMdd}.csv");
    }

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


