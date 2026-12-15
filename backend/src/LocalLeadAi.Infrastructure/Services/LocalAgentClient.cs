using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LocalLeadAi.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;

namespace LocalLeadAi.Infrastructure.Services;

public sealed record AgentScore(double FinalScore, Dictionary<string, double> ScoringDetails, DateTime CalculatedAt);
public sealed record AgentAuditResult(Guid BusinessId, WebsiteAnalysis Analysis, AgentScore LeadScore, string Mode);
public sealed record AgentStatus(bool Enabled, bool Available, string? Mode = null);
public sealed record AgentRagDocument(Guid Id, string Title, string Text);
public sealed record AgentRagSource(Guid Id, string Title, string Excerpt);
public sealed record AgentRagAnswer(string Answer, string[] Recommendations, string? OutreachDraft, AgentRagSource[] Sources, string? Model, string Mode = "local-bm25-gemini");
public sealed record AgentRagStatus(bool Enabled, bool Configured, string? Model = null, string? Retrieval = null, int DailyRequestLimit = 0, bool Available = false);
public sealed record AgentLeadPitchRequest(string CompanyName, string BusinessName, string Category, string? City, string? Website, bool HasHttps, bool MobileFriendly, string? TechStack, string? Notes);
public sealed record AgentLeadPitchResult(string SalesHook, string RecommendedService, string WhatsappPitch, string EmailSubject, string EmailBody, string CallOpener, string? Model);
public sealed record AgentSummarizeNotesRequest(string BusinessName, string CurrentStage, string Notes);
public sealed record AgentSummarizeNotesResult(string CleanSummary, string SuggestedStage, string NextAction, string? Model);
public sealed record AgentParseSearchRequest(string Query);
public sealed record AgentParseSearchResult(string Category, string LocationQuery, string Service, bool ContactableOnly, string? Model);
public sealed record AgentSalesRequest(string Task, string CompanyName, List<AgentRagDocument> Documents, string ApprovedInputs);
public sealed record AgentSalesResult(string Summary, string NextAction, string? Message, Guid[] Citations, string? Model);
public sealed record AgentContactEvidence(string SourceUrl, string Excerpt);
public sealed record AgentContactResult(Guid BusinessId, string State, string[] Phones, bool IdentityMatched, bool ClosureDetected, AgentContactEvidence[] Evidence, DateTime CheckedAt, string Mode, string? Limitation = null, string? Website = null, string? DiscoveryStatus = null, string[]? DiscoverySources = null, string? SearchSuggestionsHtml = null, bool SearchCompleted = false, int FetchFailures = 0);
public sealed class AgentRagException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class LocalAgentClient
{
    public record PublicEvidence(string State, string Message, string? Phone = null, string? Website = null, string? SourceUrl = null);
    public record PublicListing(string Name, string Phone, string Address, string City, string Category, string? Website, string Source);
    public async Task<PublicEvidence> VerifyPublicAsync(Business b, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync("v1/public/verify", new { businessId = b.Id, name = b.Name, city = b.City ?? "", category = b.Category ?? "", phone = b.Phone }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PublicEvidence>(cancellationToken: ct) ?? new("Unconfirmed", "No public evidence.");
    }
    public async Task<IReadOnlyList<Business>> DiscoverPublicAsync(string category, string city, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync("v1/public/discover", new { category, city }, ct);
        response.EnsureSuccessStatusCode();
        var rows = await response.Content.ReadFromJsonAsync<PublicListing[]>(cancellationToken: ct) ?? [];
        return rows.Where(r => Uri.TryCreate(r.Source, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && r.Source.Length <= 240)
            .Select(r => new Business { GooglePlaceId = "public:" + r.Source, Name = r.Name, Phone = r.Phone, Address = r.Address, City = r.City, State = "Kerala", Country = "India", Category = r.Category, Website = r.Website }).ToArray();
    }
    private readonly HttpClient _http;
    private readonly LocalAgentOptions _options;
    private readonly IConfiguration _configuration;

    public LocalAgentClient(HttpClient http, IOptions<LocalAgentOptions> options, IConfiguration configuration)
    {
        _http = http;
        _options = options.Value;
        _configuration = configuration;
        if (!_options.IsValid()) throw new InvalidOperationException("Invalid local agent configuration.");
        if (_options.Enabled)
        {
            _http.BaseAddress = new Uri(_options.BaseUrl);
            _http.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
            _http.MaxResponseContentBufferSize = 65536;
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        }
    }

    public async Task<AgentAuditResult> AuditAsync(Business business, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) throw new InvalidOperationException("Local agent is disabled.");
        using var response = await _http.PostAsJsonAsync("v1/audits/website", new
        {
            businessId = business.Id, website = business.Website, phone = business.Phone, rating = business.Rating,
            weights = new
            {
                noWebsite = _configuration.GetValue("ScoringWeights:NoWebsite", 30.0),
                noHttps = _configuration.GetValue("ScoringWeights:NoHttps", 15.0),
                noResponsive = _configuration.GetValue("ScoringWeights:NoResponsive", 15.0),
                missingContact = _configuration.GetValue("ScoringWeights:MissingContact", 20.0),
                noSocial = _configuration.GetValue("ScoringWeights:NoSocial", 10.0),
                lowRating = _configuration.GetValue("ScoringWeights:LowRating", 10.0),
            },
        }, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<AgentAuditResult>(cancellationToken: cancellationToken)
            ?? throw new JsonException("Local agent returned no audit.");
        if (result.BusinessId != business.Id || result.Mode != "deterministic" || result.Analysis == null || result.LeadScore == null ||
            !ValidScore(result.Analysis.WebsiteQualityScore) || !ValidScore(result.LeadScore.FinalScore) ||
            (result.Analysis.PageSpeedScore.HasValue && !ValidScore(result.Analysis.PageSpeedScore.Value)) ||
            result.LeadScore.ScoringDetails == null || result.LeadScore.ScoringDetails.Any(p => !double.IsFinite(p.Value) || p.Value < 0) ||
            result.Analysis.AnalyzedAt == default || result.LeadScore.CalculatedAt == default)
            throw new JsonException("Local agent returned an invalid or mismatched audit.");
        return result;
    }

    public async Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) return new(false, false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            using var response = await _http.GetAsync("v1/capabilities", timeout.Token);
            if (!response.IsSuccessStatusCode) return new(true, false);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var root = body.RootElement;
            var available = root.TryGetProperty("contractVersion", out var version) && version.GetInt32() == 1 &&
                root.TryGetProperty("mode", out var mode) && mode.GetString() == "deterministic" &&
                root.TryGetProperty("tools", out var tools) && tools.EnumerateArray().Any(t => t.GetString() == "website_audit");
            return new(true, available, available ? "deterministic" : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or FormatException)
        {
            return new(true, false);
        }
    }

    public async Task<AgentRagStatus> GetRagStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) return new(false, false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var status = await _http.GetFromJsonAsync<AgentRagStatus>("v1/rag/status", timeout.Token);
            return status == null ? new(true, false) : status with { Available = true };
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            return new(true, false);
        }
    }

    public async Task<AgentRagAnswer> AskRagAsync(string question, List<AgentRagDocument> documents, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled) throw new AgentRagException(503, "Local agent is disabled.");
        // Respect the agent's 16 KiB input limit even when JSON escapes Unicode.
        while (documents.Count > 0 && JsonSerializer.SerializeToUtf8Bytes(new { question, documents }, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Length > 15000)
            documents.RemoveAt(documents.Count - 1);
        if (documents.Count == 0) throw new AgentRagException(400, "Question and evidence exceed the safe input limit.");
        try
        {
            using var response = await _http.PostAsJsonAsync("v1/rag/answer", new { question, documents }, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new AgentRagException(response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? 429 : 503,
                    response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? "AI request limit reached or assistant busy. Try again later." : "Gemini is unavailable. Check the configured key, model and quota.");
            var result = await response.Content.ReadFromJsonAsync<AgentRagAnswer>(cancellationToken: cancellationToken)
                ?? throw new JsonException("Missing assistant answer.");
            var allowed = documents.Select(document => document.Id).ToHashSet();
            if (result.Mode != "local-bm25-gemini" || string.IsNullOrWhiteSpace(result.Answer) || result.Answer.Length > 5000 ||
                result.Sources == null || result.Sources.Length > 5 || result.Sources.Any(source => !allowed.Contains(source.Id)) ||
                result.Recommendations == null || result.Recommendations.Length > 5 || result.OutreachDraft?.Length > 1600)
                throw new JsonException("Invalid assistant evidence.");
            return result;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new AgentRagException(503, "AI assistant did not return a valid response. No CRM data was changed.");
        }
    }

    public Task<AgentLeadPitchResult> GenerateLeadPitchAsync(AgentLeadPitchRequest payload, CancellationToken cancellationToken = default) =>
        PostStructuredAsync<AgentLeadPitchRequest, AgentLeadPitchResult>("v1/rag/lead-pitch", payload, cancellationToken);

    public Task<AgentSummarizeNotesResult> SummarizeNotesAsync(AgentSummarizeNotesRequest payload, CancellationToken cancellationToken = default) =>
        PostStructuredAsync<AgentSummarizeNotesRequest, AgentSummarizeNotesResult>("v1/rag/summarize-notes", payload, cancellationToken);

    public Task<AgentParseSearchResult> ParseSearchAsync(AgentParseSearchRequest payload, CancellationToken cancellationToken = default) =>
        PostStructuredAsync<AgentParseSearchRequest, AgentParseSearchResult>("v1/rag/parse-search", payload, cancellationToken);

    public async Task<AgentSalesResult> GenerateSalesDraftAsync(AgentSalesRequest payload, CancellationToken cancellationToken = default)
    {
        if (JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Length > 15000)
            throw new AgentRagException(400, "The selected evidence is too long for AI processing. Shorten the scope or use the saved-facts draft.");
        var result = await PostStructuredAsync<AgentSalesRequest, AgentSalesResult>("v1/rag/sales-draft", payload, cancellationToken);
        var allowed = payload.Documents.Select(d => d.Id).ToHashSet();
        if (string.IsNullOrWhiteSpace(result.Summary) || result.Summary.Length > 800 || string.IsNullOrWhiteSpace(result.NextAction) ||
            result.NextAction.Length > 400 || result.Message?.Length > 1200 || result.Citations == null || result.Citations.Length is < 1 or > 10 || result.Citations.Any(id => !allowed.Contains(id)))
            throw new AgentRagException(503, "AI returned an invalid or unsupported evidence reference. Use the saved-facts draft.");
        return result;
    }

    private async Task<TResponse> PostStructuredAsync<TRequest, TResponse>(string path, TRequest payload, CancellationToken cancellationToken)
    {
        if (!_options.Enabled) throw new AgentRagException(503, "Local agent is disabled.");
        try
        {
            using var response = await _http.PostAsJsonAsync(path, payload, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new AgentRagException(response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? 429 : 503,
                    response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? "AI request limit reached or assistant busy. Try again later." : "Gemini is unavailable. Check the configured key, model and quota.");
            return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: cancellationToken)
                ?? throw new JsonException("Missing AI response.");
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new AgentRagException(503, "AI assistant did not return a valid response.");
        }
    }

    private static bool ValidScore(double value) => double.IsFinite(value) && value is >= 0 and <= 100;

    public async Task<AgentContactResult> CheckContactAsync(Business business, string website, CancellationToken ct)
    {
        if (!_options.Enabled) throw new AgentRagException(503, "The website-checking agent is disabled.");
        try
        {
            using var response = await _http.PostAsJsonAsync("v1/contacts/check", new { businessId = business.Id, name = business.Name, city = business.City ?? "", phone = business.Phone, website }, ct);
            if (!response.IsSuccessStatusCode) throw new AgentRagException(503, "The official website could not be checked securely. No phone or business status was changed.");
            var result = await response.Content.ReadFromJsonAsync<AgentContactResult>(cancellationToken: ct);
            if (result == null || result.BusinessId != business.Id || result.Mode != "official-website-evidence" ||
                result.State is not ("ClosedEvidence" or "WebsiteMatched" or "Conflict" or "Unconfirmed") || result.Phones == null || result.Phones.Length > 10 ||
                result.Phones.Any(p => !System.Text.RegularExpressions.Regex.IsMatch(p, @"^\+[1-9][0-9]{10,14}$")) || result.Evidence == null || result.Evidence.Length > 3 ||
                result.Evidence.Any(e => e.Excerpt.Length > 600 || !Uri.TryCreate(e.SourceUrl, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) ||
                result.CheckedAt < DateTime.UtcNow.AddMinutes(-5) || result.CheckedAt > DateTime.UtcNow.AddMinutes(1) ||
                result.State == "ClosedEvidence" && !result.ClosureDetected ||
                result.State != "Unconfirmed" && (!result.IdentityMatched || result.Evidence.Length == 0))
                throw new AgentRagException(503, "The agent returned invalid website evidence. No change was proposed.");
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        { throw new AgentRagException(503, "The website check timed out or returned invalid evidence. No phone or business status was changed."); }
    }

    public async Task<AgentContactResult> DiscoverContactAsync(Business business, CancellationToken ct)
    {
        if (!_options.Enabled) throw new AgentRagException(503, "The contact discovery agent is disabled.");
        try
        {
            using var response = await _http.PostAsJsonAsync("v1/contacts/discover", new { businessId = business.Id, name = business.Name, city = business.City ?? "", category = business.Category ?? "", phone = business.Phone, website = business.Website }, ct);
            if (!response.IsSuccessStatusCode) throw new AgentRagException(503, "Automatic website discovery is unavailable.");
            var result = await response.Content.ReadFromJsonAsync<AgentContactResult>(cancellationToken: ct);
            if (result == null || result.BusinessId != business.Id || result.Mode != "official-website-evidence" || result.State is not ("ClosedEvidence" or "WebsiteMatched" or "Conflict" or "Unconfirmed") ||
                result.Phones == null || result.Phones.Length > 10 || result.Phones.Any(p => !System.Text.RegularExpressions.Regex.IsMatch(p, @"^\+[1-9][0-9]{10,14}$")) ||
                result.Evidence == null || result.Evidence.Length > 3 || result.Evidence.Any(e => e.Excerpt.Length > 600 || !Uri.TryCreate(e.SourceUrl, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) ||
                result.DiscoveryStatus is not ("NeedsIdentity" or "ProviderUnavailable" or "ExistingWebsiteChecked" or "WebsiteFound" or "NoOfficialWebsite" or "Ambiguous") || result.Limitation?.Length > 1000 || result.FetchFailures is < 0 or > 6 ||
                result.CheckedAt < DateTime.UtcNow.AddMinutes(-5) || result.CheckedAt > DateTime.UtcNow.AddMinutes(1) || result.DiscoverySources?.Length > 6 || result.DiscoverySources?.Any(s => s.Length > 2048) == true || result.SearchSuggestionsHtml?.Length > 20000 ||
                result.State == "ClosedEvidence" && !result.ClosureDetected || result.State != "Unconfirmed" && (!result.IdentityMatched || result.Evidence.Length == 0 || !Uri.TryCreate(result.Website, UriKind.Absolute, out var site) || site.Scheme is not ("http" or "https")) || result.Website?.Length > 500)
                throw new AgentRagException(503, "The agent returned invalid discovery evidence. No changes were proposed.");
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        { throw new AgentRagException(503, "Automatic discovery timed out or returned invalid evidence."); }
    }
}
