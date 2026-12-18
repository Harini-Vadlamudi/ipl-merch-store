using IplStore.Application.Contracts;
using IplStore.Domain.Entities;

namespace IplStore.Application.Abstractions;

public interface IUserRepository
{
    Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct);
    Task CreateAsync(UserAccount user, CancellationToken ct);
    Task UpdateAsync(UserAccount user, CancellationToken ct);
}

public interface IRoleRepository
{
    Task<IReadOnlyList<Role>> GetAllAsync(CancellationToken ct);
    Task<IReadOnlyList<Role>> GetByIdsAsync(IEnumerable<string> roleIds, CancellationToken ct);
    Task<Role?> GetByIdAsync(string id, CancellationToken ct);
    Task UpsertAsync(Role role, CancellationToken ct);
}

public interface IProductRepository
{
    Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct);
    Task<Product?> GetByIdAsync(string franchise, string productId, CancellationToken ct);
    Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> productIds, CancellationToken ct);
    Task UpdateWithOptimisticConcurrencyAsync(Product product, ProductAuditEntry audit, CancellationToken ct);
    Task CreateAsync(Product product, ProductAuditEntry initialAudit, CancellationToken ct);
    Task<IReadOnlyDictionary<string, Product>> GetByKeysAsync(IEnumerable<(string ProductId, string Franchise)> keys, CancellationToken ct);
}

public interface ICartRepository
{
    Task<Cart?> GetByUserIdAsync(string userId, CancellationToken ct);
    Task SaveAsync(Cart cart, CancellationToken ct);
}

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(string userId, string orderId, CancellationToken ct);
    Task CreateAsync(Order order, CancellationToken ct);
    Task<PagedResult<Order>> GetUserOrdersAsync(string userId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int pageSize, string? continuationToken, CancellationToken ct);
}

public interface IIdempotencyRepository
{
    Task<string?> GetSavedResponseAsync(string scopeKey, string requestId, CancellationToken ct);
    Task SaveResponseAsync(string scopeKey, string requestId, string responseJson, CancellationToken ct);
}

public interface IJwtTokenGenerator
{
    string GenerateToken(UserAccount user, IReadOnlyList<Role> roles, IReadOnlyList<string> permissions);
}