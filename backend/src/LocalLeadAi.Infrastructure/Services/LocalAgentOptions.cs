namespace LocalLeadAi.Infrastructure.Services;

public sealed class LocalAgentOptions
{
    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "http://127.0.0.1:8001/";
    public string ApiKey { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 25;

    public bool IsValid() => !Enabled ||
        (ApiKey.Length >= 32 && ApiKey.All(c => c is >= '!' and <= '~') &&
         TimeoutSeconds is >= 1 and <= 60 && Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) &&
         uri.Scheme == "http" && uri.Host is "127.0.0.1" or "localhost" or "[::1]" &&
         uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment));
}
