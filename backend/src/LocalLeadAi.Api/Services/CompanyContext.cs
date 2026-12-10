using System.Security.Claims;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Api.Services;

public static class CompanyContext
{
    public const string HeaderName = "X-Company-Id";

    public static bool HasCompanyClaim(ClaimsPrincipal user) =>
        CompanyCatalog.Normalize(user.FindFirst("company")?.Value) is not null;

    public static string ResolveCompany(ClaimsPrincipal user, HttpRequest? request = null)
    {
        var claimCompany = CompanyCatalog.Normalize(user.FindFirst("company")?.Value);
        if (claimCompany is not null)
        {
            return claimCompany;
        }

        if (user.IsInRole("Admin"))
        {
            var requested = request?.Headers[HeaderName].FirstOrDefault();
            return CompanyCatalog.Normalize(requested) ?? CompanyCatalog.Neoriz;
        }

        return CompanyCatalog.Neoriz;
    }

    public static bool IsMainAdmin(ClaimsPrincipal user) =>
        user.IsInRole("Admin") && string.IsNullOrWhiteSpace(user.FindFirst("company")?.Value);

    public static IQueryable<Lead> FilterLeads(IQueryable<Lead> query, ClaimsPrincipal user, HttpRequest? request, Guid userId)
    {
        if (user.IsInRole("Admin") || HasCompanyClaim(user))
        {
            var company = ResolveCompany(user, request);
            return query.Where(l => l.CompanySlug == company);
        }

        return query.Where(l => l.AssignedUserId == userId);
    }

    public static bool CanAccessLead(Lead lead, ClaimsPrincipal user, HttpRequest? request, Guid? userId)
    {
        if (user.IsInRole("Admin") || HasCompanyClaim(user))
        {
            return lead.CompanySlug == ResolveCompany(user, request);
        }

        return userId.HasValue && lead.AssignedUserId == userId.Value;
    }
}
