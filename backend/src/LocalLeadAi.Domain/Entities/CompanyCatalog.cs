namespace LocalLeadAi.Domain.Entities;

/// <summary>
/// Supported isolated company workspaces.
/// </summary>
public static class CompanyCatalog
{
    public const string Neoriz = "neoriz";
    public const string Emblingo = "emblingo";

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            Neoriz or "neoriz solutions" => Neoriz,
            Emblingo or "emblingo technologies" => Emblingo,
            _ => null
        };
    }

    public static string DisplayName(string? slug) => Normalize(slug) switch
    {
        Emblingo => "Emblingo Technologies",
        Neoriz => "Neoriz Solutions",
        _ => "All Companies"
    };
}
