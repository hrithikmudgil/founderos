using Founderos.Common.Auth;
using Founderos.Common.Errors;
using Founderos.Common.Outbox;
using IdentityProfile.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityProfile.Domain;

/// <summary>Registration, login and refresh-token rotation.</summary>
public sealed class AccountService(
    IdentityDb db,
    IEventOutbox outbox,
    JwtTokenIssuer tokens,
    IPasswordHasher<User> hasher,
    TimeProvider time,
    ILogger<AccountService> logger)
{
    private const string InvalidCredentials = "Invalid e-mail or password.";
    private const string InvalidRefreshToken = "The refresh token is invalid or expired.";

    // Verified against when the e-mail is unknown, so a failed login takes as long either way.
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<User>().HashPassword(new User(), "dummy-password-for-timing"));

    /// <summary>Creates the tenant, the user and an empty profile, and stages <c>identity.user-registered.v1</c>, in one transaction.</summary>
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var input = AuthRules.ValidateRegistration(request);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == input.NormalizedEmail, ct))
        {
            throw new ConflictException("An account with this e-mail already exists.");
        }

        var now = time.GetUtcNow();
        var tenant = new Tenant { Id = Guid.NewGuid(), Name = input.DisplayName, CreatedAt = now };
        var user = new User
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Email = input.Email,
            NormalizedEmail = input.NormalizedEmail,
            DisplayName = input.DisplayName,
            Role = input.Role,
            CreatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, input.Password);
        var profile = new Profile { UserId = user.Id, TenantId = tenant.Id, Role = user.Role, UpdatedAt = now };
        profile.Completeness = ProfileRules.Completeness(profile);

        db.Tenants.Add(tenant);
        db.Users.Add(user);
        db.Profiles.Add(profile);
        outbox.Enqueue(
            IdentityEvents.UserRegistered,
            new UserRegisteredV1(user.Id.ToString(), user.Email, user.DisplayName, user.Role),
            tenant.Id.ToString());
        var refresh = AddRefreshToken(user.Id, now);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two registrations with the same e-mail at once: the unique index rejected the second.
            if (await EmailTakenAsync(input.NormalizedEmail)) throw new ConflictException("An account with this e-mail already exists.");
            throw;
        }

        logger.LogInformation("Registered user {UserId} with role {Role} in tenant {TenantId}", user.Id, user.Role, user.TenantId);
        return Issue(user, refresh);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var email = AuthRules.NormalizeEmail(request.Email ?? string.Empty);
        var password = request.Password ?? string.Empty;
        var user = email.Length == 0 ? null : await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email, ct);

        if (user is null)
        {
            hasher.VerifyHashedPassword(new User(), DummyHash.Value, password);
            throw Unauthorized(InvalidCredentials);
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) throw Unauthorized(InvalidCredentials);

        var now = time.GetUtcNow();
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
        }
        var refresh = AddRefreshToken(user.Id, now);
        await db.SaveChangesAsync(ct);
        return Issue(user, refresh);
    }

    /// <summary>
    /// Exchanges a refresh token for a new access token and a new refresh token; the used token is revoked.
    /// Presenting a token that was already revoked (possible theft) revokes every active token of the user.
    /// </summary>
    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) throw Unauthorized(InvalidRefreshToken);

        var hash = AuthRules.HashRefreshToken(request.RefreshToken);
        var stored = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        var now = time.GetUtcNow();
        if (stored is null) throw Unauthorized(InvalidRefreshToken);

        if (stored.RevokedAt is not null)
        {
            var revoked = await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            logger.LogWarning("Revoked refresh token reused for user {UserId}; revoked {Count} active tokens", stored.UserId, revoked);
            throw Unauthorized(InvalidRefreshToken);
        }
        if (stored.ExpiresAt <= now) throw Unauthorized(InvalidRefreshToken);

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == stored.UserId, ct)
            ?? throw Unauthorized(InvalidRefreshToken);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var replacement = AddRefreshToken(user.Id, now);
        // Conditional update: of two concurrent refreshes with the same token, only one wins.
        var updated = await db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedById, replacement.Entity.Id), ct);
        if (updated != 1) throw Unauthorized(InvalidRefreshToken);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Issue(user, replacement);
    }

    public async Task<MeResponse> GetMeAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct)
            ?? throw new NotFoundException("The user does not exist.");
        return ToMe(user);
    }

    internal static MeResponse ToMe(User u) => new(u.Id, u.TenantId, u.Email, u.DisplayName, u.Role, u.CreatedAt);

    private (string Token, RefreshToken Entity) AddRefreshToken(Guid userId, DateTimeOffset now)
    {
        var token = AuthRules.NewRefreshToken();
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = AuthRules.HashRefreshToken(token),
            CreatedAt = now,
            ExpiresAt = now + AuthRules.RefreshTokenLifetime,
        };
        db.RefreshTokens.Add(entity);
        return (token, entity);
    }

    private AuthResponse Issue(User user, (string Token, RefreshToken Entity) refresh) => new(
        tokens.CreateAccessToken(user.Id.ToString(), user.Role, user.TenantId.ToString()),
        refresh.Token,
        (int)JwtTokenIssuer.AccessTokenLifetime.TotalSeconds,
        "Bearer",
        ToMe(user));

    private async Task<bool> EmailTakenAsync(string normalizedEmail)
    {
        db.ChangeTracker.Clear();
        return await db.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail);
    }

    private static AppException Unauthorized(string detail) => new(StatusCodes.Status401Unauthorized, "Unauthorized", detail);
}
