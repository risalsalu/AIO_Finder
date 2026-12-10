namespace LocalLeadAi.Domain.Entities;

public static class DemoBusinesses
{
    // Match only unchanged, known fixtures. Real records and edited websites are unaffected.
    private static readonly (Guid Id, string PlaceId, string Website)[] Fixtures =
    [
        (Guid.Parse("a5180f9e-c852-47cc-9e67-d3eb97c11f71"), "chicago-coffee-roasters-1", "https://chicagocoffeeroasters-fake.com"),
        (Guid.Parse("df6655c6-b52b-47e2-a08b-be7e0e7a2b99"), "west-loop-dental-2", ""),
        (Guid.Parse("f932e65c-619f-4318-971c-7cb884b2e88a"), "loop-fitness-3", "http://loopfitness-fake-http.com"),
        (Guid.Parse("182390ff-4e94-4d89-9801-b847119bc9e5"), "chicago-art-hotel-4", "https://arthotelchicago-fake.com"),
        (Guid.Parse("962130ff-a0ff-4d1a-be1e-7cb318bcde72"), "downtown-salon-5", "https://downtownsalonchicago-fake.com"),
    ];

    public static bool IsUnchangedFixture(Business business) => Fixtures.Any(f => f.Id == business.Id &&
        f.PlaceId == business.GooglePlaceId && string.Equals(f.Website, business.Website?.Trim() ?? "", StringComparison.OrdinalIgnoreCase));
}
