using Founderos.Common.Errors;
using Founderos.Common.Outbox;
using IdentityProfile.Data;
using Microsoft.EntityFrameworkCore;

namespace IdentityProfile.Domain;

/// <summary>Reads and replaces the caller's profile. Every query is filtered by user id and tenant id.</summary>
public sealed class ProfileService(IdentityDb db, IEventOutbox outbox, TimeProvider time)
{
    public async Task<ProfileResponse> GetAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var (user, profile) = await LoadAsync(userId, tenantId, tracking: false, ct);
        return ProfileRules.ToResponse(profile, user.DisplayName);
    }

    /// <summary>Replaces the profile and stages <c>identity.profile-updated.v1</c> in the same transaction.</summary>
    public async Task<ProfileResponse> UpdateAsync(Guid userId, Guid tenantId, UpdateProfileRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (user, profile) = await LoadAsync(userId, tenantId, tracking: true, ct);

        var displayName = ProfileRules.Apply(request, user.Role, profile, time.GetUtcNow());
        if (displayName is not null) user.DisplayName = displayName;

        outbox.Enqueue(IdentityEvents.ProfileUpdated, ProfileRules.ToEvent(profile, user.DisplayName), tenantId.ToString());
        await db.SaveChangesAsync(ct);
        return ProfileRules.ToResponse(profile, user.DisplayName);
    }

    private async Task<(User User, Profile Profile)> LoadAsync(Guid userId, Guid tenantId, bool tracking, CancellationToken ct)
    {
        var users = tracking ? db.Users : db.Users.AsNoTracking();
        var profiles = tracking ? db.Profiles : db.Profiles.AsNoTracking();

        var user = await users.SingleOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId, ct)
            ?? throw new NotFoundException("The user does not exist.");
        // Registration creates the profile row together with the user.
        var profile = await profiles.SingleOrDefaultAsync(p => p.UserId == userId && p.TenantId == tenantId, ct)
            ?? throw new NotFoundException("The profile does not exist.");
        return (user, profile);
    }
}
