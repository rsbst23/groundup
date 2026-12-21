using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Core.Models;
using GroundUp.Repositories;
using GroundUp.Tests.Integration.Auth;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Filtering;

/// <summary>
/// GU-92B Requirement 2: filters and sorts on a nested property (<c>Membership.User</c>, a real navigation),
/// over Postgres. Every case runs twice: through a <see cref="ListFieldMap{TEntity}"/> field
/// (<c>m =&gt; m.User.Email</c>) and through a dot path (<c>User.Email</c>, no field map), the two ways
/// a list names a field.
/// </summary>
[Collection("AuthFlow")]
public sealed class NestedListFilterTests : AuthFlowTestBase
{
    private static readonly ListQueryOptions<Membership> FieldMap = new()
    {
        Fields = new ListFieldMap<Membership>()
            .SortAndFilter("email", m => m.User.Email)
            .SortAndFilter("displayName", m => m.User.DisplayName)
            .SortAndFilter("createdAt", m => m.User.CreatedAt)
            .Filter("realmName", m => m.User.RealmName),
        TieBreaker = m => m.UserId
    };

    public NestedListFilterTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    /// <summary>A field's name in each way: the field map's name, and the dot path.</summary>
    public static TheoryData<bool> BothWays => new() { true, false };

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task Contains_OnANestedString_MatchesTheSubstring(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams { ContainsFilters = { [Field("email", fieldMap)] = "ann" } });

        names.Should().Equal("Ann");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task Exact_OnANestedString_MatchesCaseInsensitively(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams { Filters = { [Field("displayName", fieldMap)] = "BOB" } });

        names.Should().Equal("Bob");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task SeveralValues_OnANestedString_MatchesAny(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams
        {
            MultiValueFilters = { [Field("email", fieldMap)] = [org.Email("ann"), org.Email("cat")] }
        });

        names.Should().Equal("Ann", "Cat");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task SeveralValues_EmptyValueOnANestedNullable_MatchesNull(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams { MultiValueFilters = { [Field("realmName", fieldMap)] = [""] } });

        names.Should().Equal("Ann", "Bob");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task SeveralValues_EmptyValueAndARealm_MatchesEither(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams
        {
            MultiValueFilters = { [Field("realmName", fieldMap)] = ["", org.Realm] }
        });

        names.Should().Equal("Ann", "Bob", "Cat");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task Range_OnANestedDate_IsInclusive(bool fieldMap)
    {
        var org = await SeedAsync();

        var names = await NamesAsync(org, fieldMap, new FilterParams
        {
            MinFilters = { [Field("createdAt", fieldMap)] = "2026-02-01T00:00:00Z" },
            MaxFilters = { [Field("createdAt", fieldMap)] = "2026-03-01T00:00:00Z" }
        });

        names.Should().Equal("Bob", "Cat");
    }

    [Theory]
    [MemberData(nameof(BothWays))]
    public async Task Sort_OnANestedString_BothWays(bool fieldMap)
    {
        var org = await SeedAsync();
        var field = Field("displayName", fieldMap);

        var ascending = await NamesAsync(org, fieldMap, new FilterParams { SortBy = field }, keepOrder: true);
        var descending = await NamesAsync(org, fieldMap, new FilterParams { SortBy = $"{field} desc" }, keepOrder: true);

        ascending.Should().Equal("Ann", "Bob", "Cat");
        descending.Should().Equal("Cat", "Bob", "Ann");
    }

    private static string Field(string name, bool fieldMap) => fieldMap ? name : name switch
    {
        "email" => "User.Email",
        "displayName" => "User.DisplayName",
        "createdAt" => "User.CreatedAt",
        "realmName" => "User.RealmName",
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    private sealed record Org(Guid TenantId, string Suffix, string Realm)
    {
        public string Email(string name) => $"{name}-{Suffix}@nested.test";
    }

    /// <summary>
    /// Three members of a new organization: Ann (shared realm, created in January), Bob (shared realm,
    /// February), Cat (a realm, March).
    /// </summary>
    private async Task<Org> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var org = new Org(await SeedTenantAsync($"Nested {suffix}", $"nested-{suffix}"), suffix, $"org-{suffix}");
        var people = new (string Name, string? Realm, DateTime CreatedAt)[]
        {
            ("Ann", null, new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)),
            ("Bob", null, new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc)),
            ("Cat", org.Realm, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc))
        };
        foreach (var (name, realm, createdAt) in people)
        {
            var userId = await SeedUserAsync($"kc-{name}-{suffix}", org.Email(name.ToLowerInvariant()), name, realm);
            await SeedMembershipAsync(userId, org.TenantId);
            await using var context = Fixture.CreateAuthDbContext();
            await context.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, createdAt));
        }

        return org;
    }

    private async Task<List<string>> NamesAsync(Org org, bool fieldMap, FilterParams filters, bool keepOrder = false)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var page = await context.Set<Membership>().AsNoTracking()
            .Where(m => m.ScopeId == org.TenantId)
            .ToPagedListAsync(filters with { PageSize = 100 }, m => m.User.DisplayName, fieldMap ? FieldMap : null);
        return keepOrder ? page.Items.ToList() : page.Items.OrderBy(n => n).ToList();
    }
}
