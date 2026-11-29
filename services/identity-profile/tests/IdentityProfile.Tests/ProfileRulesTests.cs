using Founderos.Common.Auth;
using Founderos.Common.Errors;
using IdentityProfile.Data;
using IdentityProfile.Domain;

namespace IdentityProfile.Tests;

public class ProfileRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    private static Profile Empty(string role) => new() { UserId = Guid.NewGuid(), TenantId = Guid.NewGuid(), Role = role };

    private static FounderSection FullFounder() =>
        new("AgriSense", "AgriTech", "MVP", 4, ["IoT hardware"], ["Backend development"]);

    [Fact]
    public void Full_founder_profile_is_100_percent_complete()
    {
        var p = Empty(Roles.Founder);
        ProfileRules.Apply(new UpdateProfileRequest(null, "Rohtak", "Soil sensors.", FullFounder(), null), Roles.Founder, p, Now);
        Assert.Equal(100, p.Completeness);
        Assert.Equal(Now, p.UpdatedAt);
    }

    [Fact]
    public void Empty_profiles_are_0_percent_complete()
    {
        foreach (var role in Roles.All) Assert.Equal(0, ProfileRules.Completeness(Empty(role)));
    }

    [Theory]
    // Founder has 8 parts: 3 of 8 = 37.5 -> 38 (rounded half away from zero).
    [InlineData(3, 38)]
    [InlineData(4, 50)]
    [InlineData(7, 88)]
    public void Founder_completeness_counts_eight_parts(int filled, int expected)
    {
        var p = Empty(Roles.Founder);
        Action<Profile>[] setters =
        [
            x => x.StartupName = "A", x => x.Sector = "B", x => x.Stage = "seed", x => x.City = "C",
            x => x.TeamSize = 2, x => x.Bio = "D", x => x.Offers = ["e"], x => x.Asks = ["f"],
        ];
        foreach (var set in setters.Take(filled)) set(p);
        Assert.Equal(expected, ProfileRules.Completeness(p));
    }

    [Fact]
    public void Investor_ticket_range_counts_only_with_both_ends()
    {
        var p = Empty(Roles.Investor);
        p.TicketMin = 100;
        Assert.Equal(0, ProfileRules.Completeness(p));
        p.TicketMax = 200;
        Assert.Equal(17, ProfileRules.Completeness(p)); // 1 of 6
    }

    [Fact]
    public void Mentor_completeness_uses_city_and_bio()
    {
        var p = Empty(Roles.Mentor);
        p.City = "Delhi";
        Assert.Equal(50, ProfileRules.Completeness(p));
    }

    [Fact]
    public void Text_and_lists_are_normalised()
    {
        var p = Empty(Roles.Founder);
        var section = new FounderSection("  Agri   Sense ", "AgriTech", " Pre Seed ", 3,
            ["IoT  hardware", "iot hardware", "  ", "Rural distribution"], []);
        ProfileRules.Apply(new UpdateProfileRequest(null, "  ", null, section, null), Roles.Founder, p, Now);

        Assert.Equal("Agri Sense", p.StartupName);
        Assert.Equal("pre-seed", p.Stage);
        Assert.Null(p.City);
        Assert.Equal(["IoT hardware", "Rural distribution"], p.Offers);
        Assert.Empty(p.Asks);
    }

    [Fact]
    public void Put_replaces_the_previous_values()
    {
        var p = Empty(Roles.Founder);
        ProfileRules.Apply(new UpdateProfileRequest(null, "Rohtak", "Bio", FullFounder(), null), Roles.Founder, p, Now);
        ProfileRules.Apply(new UpdateProfileRequest(null, null, null, null, null), Roles.Founder, p, Now);
        Assert.Null(p.StartupName);
        Assert.Null(p.City);
        Assert.Empty(p.Offers);
        Assert.Equal(0, p.Completeness);
    }

    [Fact]
    public void Founder_cannot_send_an_investor_section()
    {
        var ex = Assert.Throws<ValidationException>(() => ProfileRules.Apply(
            new UpdateProfileRequest(null, null, null, null, new InvestorSection([], [], null, null, [])),
            Roles.Founder, Empty(Roles.Founder), Now));
        Assert.Contains("investor", ex.Errors.Keys);
    }

    [Fact]
    public void Mentor_cannot_send_role_sections()
    {
        var ex = Assert.Throws<ValidationException>(() => ProfileRules.Apply(
            new UpdateProfileRequest(null, null, null, FullFounder(), new InvestorSection([], [], null, null, [])),
            Roles.Mentor, Empty(Roles.Mentor), Now));
        Assert.Contains("founder", ex.Errors.Keys);
        Assert.Contains("investor", ex.Errors.Keys);
    }

    [Fact]
    public void Invalid_values_are_reported_per_field()
    {
        var founder = new FounderSection(new string('x', 121), "AgriTech", "unicorn", 0,
            Enumerable.Range(0, 21).Select(i => $"offer {i}").ToList(), []);
        var ex = Assert.Throws<ValidationException>(() => ProfileRules.Apply(
            new UpdateProfileRequest("  ", null, null, founder, null), Roles.Founder, Empty(Roles.Founder), Now));

        Assert.Contains("displayName", ex.Errors.Keys);
        Assert.Contains("founder.startupName", ex.Errors.Keys);
        Assert.Contains("founder.stage", ex.Errors.Keys);
        Assert.Contains("founder.teamSize", ex.Errors.Keys);
        Assert.Contains("founder.offers", ex.Errors.Keys);
    }

    [Fact]
    public void Investor_ticket_range_must_be_ordered_and_stages_known()
    {
        var investor = new InvestorSection(["FinTech"], ["Seed", "growth", "bogus"], 500, 100, ["India"]);
        var ex = Assert.Throws<ValidationException>(() => ProfileRules.Apply(
            new UpdateProfileRequest(null, null, null, null, investor), Roles.Investor, Empty(Roles.Investor), Now));
        Assert.Contains("investor.ticketMax", ex.Errors.Keys);
        Assert.Contains("investor.stages[2]", ex.Errors.Keys);
    }

    [Fact]
    public void Invalid_request_leaves_the_profile_unchanged()
    {
        var p = Empty(Roles.Founder);
        ProfileRules.Apply(new UpdateProfileRequest(null, "Rohtak", "Bio", FullFounder(), null), Roles.Founder, p, Now);
        Assert.Throws<ValidationException>(() => ProfileRules.Apply(
            new UpdateProfileRequest(null, "Delhi", null, FullFounder() with { Stage = "bogus" }, null), Roles.Founder, p, Now));
        Assert.Equal("Rohtak", p.City);
        Assert.Equal("mvp", p.Stage);
    }

    [Fact]
    public void Investor_stages_are_canonical_and_distinct()
    {
        var p = Empty(Roles.Investor);
        var investor = new InvestorSection(["FinTech", "fintech", "AgriTech"], ["Seed", "SEED", "series a"], 100, 500, ["India"]);
        ProfileRules.Apply(new UpdateProfileRequest(null, "Mumbai", "Angel", null, investor), Roles.Investor, p, Now);
        Assert.Equal(["FinTech", "AgriTech"], p.Sectors);
        Assert.Equal(["seed", "series-a"], p.Stages);
        Assert.Equal(100, p.Completeness);
    }

    [Fact]
    public void Event_never_contains_the_email_and_response_hides_the_other_role()
    {
        var p = Empty(Roles.Investor);
        var evt = ProfileRules.ToEvent(p, "Ravi");
        Assert.DoesNotContain(typeof(ProfileUpdatedV1).GetProperties(), x => x.Name.Contains("Email", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(p.UserId.ToString(), evt.UserId);

        var response = ProfileRules.ToResponse(p, "Ravi");
        Assert.Null(response.Founder);
        Assert.NotNull(response.Investor);
    }
}
