using Founderos.Common.Errors;
using IdentityProfile.Domain;

namespace IdentityProfile.Tests;

public class AuthRulesTests
{
    [Fact]
    public void Valid_registration_is_normalised()
    {
        var r = AuthRules.ValidateRegistration(new RegisterRequest("  Asha@Example.COM ", "correct-horse-1", "  Asha   Verma ", "investor"));
        Assert.Equal("Asha@Example.COM", r.Email);
        Assert.Equal("asha@example.com", r.NormalizedEmail);
        Assert.Equal("Asha Verma", r.DisplayName);
        Assert.Equal("Investor", r.Role);
    }

    [Fact]
    public void Every_invalid_field_is_reported()
    {
        var ex = Assert.Throws<ValidationException>(() =>
            AuthRules.ValidateRegistration(new RegisterRequest("not-an-email", "short", "", "Admin")));
        Assert.Equal(["displayName", "email", "password", "role"], ex.Errors.Keys.Order());
    }

    [Theory]
    [InlineData("a@example.com", true)]
    [InlineData("a.b+tag@sub.example.in", true)]
    [InlineData("a@localhost", false)]
    [InlineData("a b@example.com", false)]
    [InlineData("Asha <a@example.com>", false)]
    [InlineData("", false)]
    public void Email_validation(string email, bool valid) => Assert.Equal(valid, AuthRules.IsValidEmail(email));

    [Fact]
    public void Refresh_tokens_are_random_and_only_the_hash_is_stable()
    {
        var a = AuthRules.NewRefreshToken();
        var b = AuthRules.NewRefreshToken();
        Assert.NotEqual(a, b);
        Assert.Equal(43, a.Length); // 32 bytes, base64url without padding
        Assert.DoesNotContain('+', a);
        Assert.DoesNotContain('/', a);

        var hash = AuthRules.HashRefreshToken(a);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, AuthRules.HashRefreshToken(a));
        Assert.NotEqual(hash, AuthRules.HashRefreshToken(b));
    }
}
