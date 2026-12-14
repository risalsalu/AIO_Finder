using System.Text.RegularExpressions;

namespace LocalLeadAi.Domain.Entities;

public record ContactVerification(string State, string Message, string? ProviderPhone = null,
    string? SourceUrl = null, DateTime? CheckedAt = null, string? CheckedPhone = null);

public static class BusinessQuality
{
    public static bool PermanentlyClosed(string? status) => Regex.Replace(status ?? "", "[^a-zA-Z]", "").ToUpperInvariant()
        is "CLOSEDPERMANENTLY" or "PERMANENTLYCLOSED";

    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || phone.Contains(';') || phone.Contains('/') || phone.Contains(',')) return "";
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("00")) digits = digits[2..];
        if (digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
        if (digits.Length == 10) digits = "91" + digits;
        return digits.Length is >= 11 and <= 15 ? digits : "";
    }

    public static bool PhonesMatch(string? left, string? right) => NormalizePhone(left) is { Length: > 0 } a && a == NormalizePhone(right);
}
