using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.DTOs.Lead;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/clients")]
public class ClientImportController(AppDbContext db) : ControllerBase
{
    [HttpGet("template")]
    public IActionResult Template()
    {
        using var stream = new MemoryStream();
        MiniExcel.SaveAs(stream, new[] { new { Name = "", Category = "", Phone = "", Email = "", Website = "", City = "", Address = "", Status = "", Notes = "", Tags = "" } });
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "client-import-template.xlsx");
    }

    [HttpPost("import")]
    [RequestSizeLimit(5_242_880)]
    public async Task<IActionResult> Import(IFormFile file)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        if (file.Length == 0 || file.Length > 5_242_880 || Path.GetExtension(file.FileName).ToLowerInvariant() != ".xlsx")
            return BadRequest(new { message = "Upload an .xlsx template up to 5 MB." });
        var requests = new List<CreateManualLeadRequest>();
        var errors = new List<string>();
        try
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;
            var rowNumber = 1;
            foreach (IDictionary<string, object> row in MiniExcel.Query(stream, useHeaderRow: true))
            {
                rowNumber++;
                if (rowNumber > 501) return BadRequest(new { message = "Maximum 500 client rows per upload." });
                string Cell(string key) => row.TryGetValue(key, out var value) ? Convert.ToString(value)?.Trim() ?? "" : "";
                if (row.Values.All(v => string.IsNullOrWhiteSpace(Convert.ToString(v)))) continue;
                if (!row.ContainsKey("Name") || !row.ContainsKey("Phone") || !row.ContainsKey("Email"))
                    return BadRequest(new { message = "Use the supplied template with Name, Phone and Email headers." });
                var statusText = Cell("Status");
                var validStatus = Enum.TryParse<LeadStatus>(statusText.Length == 0 ? "New" : statusText.Replace(" ", ""), true, out var status) && Enum.IsDefined(status);
                var request = new CreateManualLeadRequest { Name = Cell("Name"), Category = Cell("Category"), Phone = Cell("Phone"), Email = Cell("Email"), Website = Cell("Website"), City = Cell("City"), Address = Cell("Address"), Status = status, Notes = Cell("Notes"), Tags = Cell("Tags") };
                var validation = new List<ValidationResult>();
                Validator.TryValidateObject(request, new ValidationContext(request), validation, true);
                if (!validStatus) validation.Add(new ValidationResult("Invalid pipeline status."));
                if (request.Phone.Count(char.IsDigit) < 7 && !System.Net.Mail.MailAddress.TryCreate(request.Email, out _)) validation.Add(new ValidationResult("Provide a valid phone or email."));
                if (request.Email.Length > 0 && !System.Net.Mail.MailAddress.TryCreate(request.Email, out _)) validation.Add(new ValidationResult("Invalid email."));
                if (request.Website.Length > 0 && (!Uri.TryCreate(request.Website, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))) validation.Add(new ValidationResult("Website must start with https:// or http://."));
                errors.AddRange(validation.Select(v => $"Row {rowNumber}: {v.ErrorMessage}"));
                requests.Add(request);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return BadRequest(new { message = "Could not read this workbook. Download a fresh template and upload it again." }); }
        if (errors.Count > 0) return BadRequest(new { message = "No clients imported. Correct these rows and retry.", errors });
        if (requests.Count == 0) return BadRequest(new { message = "The workbook has no client rows." });
        var company = CompanyContext.ResolveCompany(User, Request);
        var existing = await db.Leads.Where(l => l.CompanySlug == company).Include(l => l.Business).ToListAsync();
        string Key(string? value) => (value ?? "").Trim().ToLowerInvariant();
        var names = existing.Select(l => Key(l.Business.Name) + "|" + Key(l.Business.City)).ToHashSet();
        var phones = existing.Where(l => !string.IsNullOrWhiteSpace(l.Business.Phone)).Select(l => new string(l.Business.Phone!.Where(char.IsDigit).ToArray())).ToHashSet();
        var emails = existing.Where(l => !string.IsNullOrWhiteSpace(l.Business.Email)).Select(l => Key(l.Business.Email)).ToHashSet();
        int imported = 0, skipped = 0;
        foreach (var r in requests)
        {
            var name = Key(r.Name) + "|" + Key(r.City);
            var phone = new string((r.Phone ?? "").Where(char.IsDigit).ToArray());
            var email = Key(r.Email);
            if (names.Contains(name) || phone.Length > 0 && phones.Contains(phone) || email.Length > 0 && emails.Contains(email)) { skipped++; continue; }
            names.Add(name); if (phone.Length > 0) phones.Add(phone); if (email.Length > 0) emails.Add(email);
            var business = new Business { GooglePlaceId = $"manual:{company}:{Guid.NewGuid():N}", Name = r.Name, Category = r.Category, Phone = r.Phone, Email = r.Email, Website = r.Website, City = r.City, Address = r.Address ?? "Manual import" };
            var lead = new Lead { Business = business, BusinessId = business.Id, CompanySlug = company, AssignedUserId = userId, Status = r.Status, Notes = r.Notes, Tags = r.Tags };
            lead.Timelines.Add(new LeadTimeline { LeadId = lead.Id, ActionType = "ExcelImported", Details = "Client imported from manually completed Excel template.", PerformedByUserId = userId });
            db.Leads.Add(lead);
            imported++;
        }
        await db.SaveChangesAsync();
        return Ok(new { imported, skipped, message = $"Imported {imported} clients; skipped {skipped} duplicates." });
    }
}
