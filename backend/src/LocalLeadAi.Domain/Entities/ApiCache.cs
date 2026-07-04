using System;

namespace LocalLeadAi.Domain.Entities;

public class ApiCache : BaseEntity
{
    public string CacheKey { get; set; } = null!;
    public string ResponseJson { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
}
