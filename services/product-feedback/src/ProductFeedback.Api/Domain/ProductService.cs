using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using ProductFeedback.Data;

namespace ProductFeedback.Domain;

/// <summary>Product CRUD. Every query is filtered by the caller's tenant id; another tenant's product is a 404.</summary>
public sealed class ProductService(ProductDb db, IEventOutbox outbox, TimeProvider time)
{
    public const string CreateScope = "POST /api/products";
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;
    public const int MaxIdempotencyKey = 200;

    /// <summary>Result of a create: the product, and whether it came from an earlier request with the same key.</summary>
    public sealed record CreateResult(ProductResponse Product, bool Replayed);

    /// <summary>
    /// Creates a product for a founder and stages <c>product.created.v1</c> in the same transaction. With an
    /// <paramref name="idempotencyKey"/>, a repeat of the same request returns the first product (no second row,
    /// no second event); the same key with a different body is 422.
    /// </summary>
    public async Task<CreateResult> CreateAsync(
        Guid userId, Guid tenantId, string? role, ProductRequest? request, string? idempotencyKey, CancellationToken ct)
    {
        if (role != Roles.Founder) throw new ForbiddenException("Only founders can add products.");
        var valid = ProductRules.Validate(request);
        var key = NormalizeKey(idempotencyKey);
        var hash = key is null ? null : Hash(valid);

        if (key is not null)
        {
            var replay = await ReplayAsync(tenantId, key, hash!, ct);
            if (replay is not null) return new CreateResult(replay, Replayed: true);
        }

        var now = ProductRules.Truncate(time.GetUtcNow());
        var product = new Product { Id = Guid.NewGuid(), TenantId = tenantId, OwnerId = userId, CreatedAt = now };
        ProductRules.Apply(valid, product, now);
        db.Products.Add(product);
        if (key is not null)
        {
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                TenantId = tenantId, Scope = CreateScope, Key = key, RequestHash = hash!, ResourceId = product.Id, CreatedAt = now,
            });
        }
        outbox.Enqueue(ProductEvents.ProductCreated, ProductRules.ToCreatedEvent(product), tenantId.ToString());

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (key is not null)
        {
            // A parallel request with the same key won the race on the primary key of idempotency_keys.
            db.ChangeTracker.Clear();
            var replay = await ReplayAsync(tenantId, key, hash!, ct);
            if (replay is not null) return new CreateResult(replay, Replayed: true);
            throw;
        }
        return new CreateResult(ProductRules.ToResponse(product), Replayed: false);
    }

    public async Task<ProductPage> ListAsync(Guid tenantId, int? limit, int? offset, CancellationToken ct)
    {
        var take = limit ?? DefaultLimit;
        var skip = offset ?? 0;
        var errors = new Dictionary<string, string[]>();
        if (take is < 1 or > MaxLimit) errors["limit"] = [$"Must be between 1 and {MaxLimit}."];
        if (skip < 0) errors["offset"] = ["Cannot be negative."];
        if (errors.Count > 0) throw new ValidationException(errors);

        var query = db.Products.AsNoTracking().Where(p => p.TenantId == tenantId);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Skip(skip).Take(take).ToListAsync(ct);
        return new ProductPage([.. page.Select(ProductRules.ToResponse)], total, take, skip);
    }

    public async Task<ProductResponse> GetAsync(Guid tenantId, Guid id, CancellationToken ct) =>
        ProductRules.ToResponse(await FindAsync(tenantId, id, tracking: false, ct));

    /// <summary>Replaces every editable field (full replacement, like PUT /api/identity/profile).</summary>
    public async Task<ProductResponse> UpdateAsync(Guid tenantId, Guid id, ProductRequest? request, CancellationToken ct)
    {
        var valid = ProductRules.Validate(request);
        var product = await FindAsync(tenantId, id, tracking: true, ct);
        ProductRules.Apply(valid, product, time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return ProductRules.ToResponse(product);
    }

    public async Task DeleteAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        var product = await FindAsync(tenantId, id, tracking: true, ct);
        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Product> FindAsync(Guid tenantId, Guid id, bool tracking, CancellationToken ct)
    {
        var products = tracking ? db.Products : db.Products.AsNoTracking();
        return await products.SingleOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct)
            ?? throw new NotFoundException("The product does not exist.");
    }

    private async Task<ProductResponse?> ReplayAsync(Guid tenantId, string key, string hash, CancellationToken ct)
    {
        var record = await db.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.TenantId == tenantId && r.Scope == CreateScope && r.Key == key, ct);
        if (record is null) return null;
        if (record.RequestHash != hash)
        {
            throw new AppException(StatusCodes.Status422UnprocessableEntity, "Idempotency key reused",
                "This Idempotency-Key was already used with a different request body.");
        }
        var product = await db.Products.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == record.ResourceId && p.TenantId == tenantId, ct)
            ?? throw new ConflictException("The product created with this Idempotency-Key has been deleted.");
        return ProductRules.ToResponse(product);
    }

    /// <summary>Null if absent; otherwise 1 to 200 visible ASCII characters (400 if not).</summary>
    internal static string? NormalizeKey(string? key)
    {
        if (key is null) return null;
        var k = key.Trim();
        if (k.Length is 0 or > MaxIdempotencyKey || k.Any(c => c is < '!' or > '~'))
        {
            throw new ValidationException("Idempotency-Key",
                $"Must be 1 to {MaxIdempotencyKey} visible ASCII characters (a UUID is a good choice).");
        }
        return k;
    }

    /// <summary>SHA-256 of the normalised request, so whitespace or letter-case differences count as the same request.</summary>
    internal static string Hash(ProductRules.ValidProduct valid) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(valid))));
}
