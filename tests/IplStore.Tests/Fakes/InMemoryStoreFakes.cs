using System.Collections.Concurrent;
using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Domain.Entities;

namespace IplStore.Tests.Fakes;

public sealed class InMemoryProductRepository : IProductRepository
{
    private readonly ConcurrentDictionary<string, (Product Product, int Version)> _store = new();
    private readonly object _lock = new();

    public List<ProductAuditEntry> Audits { get; } = new();

    public void Seed(Product product)
    {
        product.ETag = "\"v1\"";
        _store[product.Id] = (Clone(product, "\"v1\""), 1);
    }

    public Task<Product?> GetByIdAsync(string franchise, string productId, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_store.TryGetValue(productId, out var entry)
                ? Clone(entry.Product, entry.Product.ETag)
                : null);
        }
    }

    public Task<IReadOnlyDictionary<string, Product>> GetByKeysAsync(
        IEnumerable<(string ProductId, string Franchise)> keys, CancellationToken ct)
    {
        lock (_lock)
        {
            var dict = new Dictionary<string, Product>();
            foreach (var (id, _) in keys.Distinct())
            {
                if (_store.TryGetValue(id, out var entry))
                    dict[id] = Clone(entry.Product, entry.Product.ETag);
            }
            return Task.FromResult<IReadOnlyDictionary<string, Product>>(dict);
        }
    }

    public Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(
        IEnumerable<string> productIds, CancellationToken ct)
    {
        lock (_lock)
        {
            var dict = new Dictionary<string, Product>();
            foreach (var id in productIds.Distinct())
            {
                if (_store.TryGetValue(id, out var entry))
                    dict[id] = Clone(entry.Product, entry.Product.ETag);
            }
            return Task.FromResult<IReadOnlyDictionary<string, Product>>(dict);
        }
    }

    public Task CreateAsync(Product product, ProductAuditEntry initialAudit, CancellationToken ct)
    {
        lock (_lock)
        {
            product.ETag = "\"v1\"";
            _store[product.Id] = (Clone(product, "\"v1\""), 1);
            Audits.Add(initialAudit);
            return Task.CompletedTask;
        }
    }

    public Task UpdateWithOptimisticConcurrencyAsync(Product product, ProductAuditEntry audit, CancellationToken ct)
    {
        lock (_lock)
        {
            if (!_store.TryGetValue(product.Id, out var current))
                throw new NotFoundException($"Product '{product.Id}' not found.");

            // Enforce Optimistic Concurrency (_etag check)
            if (current.Product.ETag != product.ETag)
                throw new ConcurrencyConflictException($"ETag mismatch for '{product.Name}'. Expected {current.Product.ETag}, got {product.ETag}.");

            var nextVersion = current.Version + 1;
            var nextEtag = $"\"v{nextVersion}\"";
            product.ETag = nextEtag;
            _store[product.Id] = (Clone(product, nextEtag), nextVersion);
            Audits.Add(audit);
            return Task.CompletedTask;
        }
    }

    public Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct)
    {
        lock (_lock)
        {
            var filtered = _store.Values
                .Select(x => Clone(x.Product, x.Product.ETag))
                .Where(p => string.IsNullOrWhiteSpace(query.Search) || p.Name.Contains(query.Search, StringComparison.OrdinalIgnoreCase))
                .Where(p => !query.Type.HasValue || p.Type == query.Type.Value)
                .Where(p => string.IsNullOrWhiteSpace(query.Franchise) || p.Franchise.Equals(query.Franchise, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Name).ThenBy(p => p.Id)
                .ToList();

            int offset = int.TryParse(query.ContinuationToken, out var idx) ? idx : 0;
            var page = filtered.Skip(offset).Take(query.PageSize).ToList();
            string? nextToken = offset + query.PageSize < filtered.Count ? (offset + query.PageSize).ToString() : null;

            return Task.FromResult(new PagedResult<Product>(page, nextToken, nextToken is not null, filtered.Count));
        }
    }

    private static Product Clone(Product p, string etag) =>
        new(p.Id, p.Name, p.Type, p.Franchise, p.Description, p.PriceInr, p.StockQuantity, p.EditionLabel) { ETag = etag };
}

public sealed class InMemoryCartRepository : ICartRepository
{
    private readonly ConcurrentDictionary<string, Cart> _carts = new();

    public Task<Cart?> GetByUserIdAsync(string userId, CancellationToken ct) =>
        Task.FromResult(_carts.TryGetValue(userId, out var c) ? c : null);

    public Task SaveAsync(Cart cart, CancellationToken ct)
    {
        _carts[cart.UserId] = cart;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly ConcurrentDictionary<string, Order> _orders = new();

    public Task<Order?> GetByIdAsync(string userId, string orderId, CancellationToken ct) =>
        Task.FromResult(_orders.TryGetValue($"{userId}:{orderId}", out var o) ? o : null);

    public Task CreateAsync(Order order, CancellationToken ct)
    {
        _orders[$"{order.UserId}:{order.Id}"] = order;
        return Task.CompletedTask;
    }

    public Task<PagedResult<Order>> GetUserOrdersAsync(
        string userId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int pageSize, string? continuationToken, CancellationToken ct)
    {
        var list = _orders.Values
            .Where(o => o.UserId == userId)
            .Where(o => !fromUtc.HasValue || o.CreatedAtUtc >= fromUtc.Value)
            .Where(o => !toUtc.HasValue || o.CreatedAtUtc <= toUtc.Value)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToList();

        int offset = int.TryParse(continuationToken, out var idx) ? idx : 0;
        var page = list.Skip(offset).Take(pageSize).ToList();
        string? next = offset + pageSize < list.Count ? (offset + pageSize).ToString() : null;
        return Task.FromResult(new PagedResult<Order>(page, next, next is not null));
    }
}

public sealed class InMemoryIdempotencyRepository : IIdempotencyRepository
{
    private readonly ConcurrentDictionary<string, string> _records = new();

    public Task<string?> GetSavedResponseAsync(string scopeKey, string requestId, CancellationToken ct) =>
        Task.FromResult(_records.TryGetValue($"{scopeKey}:{requestId}", out var val) ? val : null);

    public Task SaveResponseAsync(string scopeKey, string requestId, string responseJson, CancellationToken ct)
    {
        _records[$"{scopeKey}:{requestId}"] = responseJson;
        return Task.CompletedTask;
    }
}
