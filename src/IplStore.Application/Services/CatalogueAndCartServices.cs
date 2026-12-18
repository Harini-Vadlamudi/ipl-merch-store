using System.Text.Json;
using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Domain.Entities;

namespace IplStore.Application.Services;

public sealed class CatalogueService(IProductRepository products)
{
    public async Task<PagedResult<ProductDto>> SearchAsync(ProductQuery query, CancellationToken ct)
    {
        var result = await products.SearchAsync(query, ct);
        var dtos = result.Items.Select(Map).ToList();
        return new PagedResult<ProductDto>(dtos, result.ContinuationToken, result.HasMore, dtos.Count);
    }

    public async Task<ProductDto> GetByIdAsync(string franchise, string id, CancellationToken ct)
    {
        var product = await products.GetByIdAsync(franchise, id, ct)
            ?? throw new NotFoundException($"Product '{id}' under franchise '{franchise}' was not found.");
        return Map(product);
    }

    public async Task<ProductDto> UpdatePriceAsync(string franchise, string id, UpdatePriceRequest req, string actor, CancellationToken ct)
    {
        var product = await products.GetByIdAsync(franchise, id, ct)
            ?? throw new NotFoundException($"Product '{id}' not found.");

        product.ETag = req.ETag;
        var audit = product.UpdatePrice(req.NewPriceInr, actor, req.Reason);
        await products.UpdateWithOptimisticConcurrencyAsync(product, audit, ct);
        return Map(product);
    }

    public async Task<ProductDto> AdjustStockAsync(string franchise, string id, UpdateStockRequest req, string actor, CancellationToken ct)
    {
        var product = await products.GetByIdAsync(franchise, id, ct)
            ?? throw new NotFoundException($"Product '{id}' not found.");

        product.ETag = req.ETag;
        var audit = product.AdjustStock(req.Delta, actor, req.Reason);
        await products.UpdateWithOptimisticConcurrencyAsync(product, audit, ct);
        return Map(product);
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest req, string actor, CancellationToken ct)
    {
        var product = new Product(
            Guid.NewGuid().ToString("N"),
            req.Name,
            req.Type,
            req.Franchise,
            req.Description,
            req.PriceInr,
            req.InitialStockQuantity,
            req.EditionLabel);

        var audit = ProductAuditEntry.ForStockChange(
            product.Id, product.Franchise, 0, product.StockQuantity, actor, "Initial product creation");

        await products.CreateAsync(product, audit, ct);
        return Map(product);
    }

    private static ProductDto Map(Product p) => new(
        p.Id, p.Name, p.Type.ToString(), p.Franchise, p.Description,
        p.PriceInr, p.StockQuantity, p.StockQuantity > 0, p.ETag, p.EditionLabel);
}

public sealed class CartService(
    ICartRepository carts,
    IProductRepository products,
    IIdempotencyRepository idempotency)
{
    public async Task<CartDto> GetCartAsync(string userId, CancellationToken ct)
    {
        var cart = await carts.GetByUserIdAsync(userId, ct) ?? new Cart { UserId = userId };
        if (cart.Lines.Count > 0)
        {
            var latest = await products.GetByKeysAsync(cart.Lines.Select(l => (l.ProductId, l.Franchise)), ct);
            if (cart.SyncWithLatestCatalogue(latest))
                await carts.SaveAsync(cart, ct);
        }
        return Map(cart);
    }

    public async Task<CartDto> UpsertItemAsync(string userId, string requestId, UpsertCartItemRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(requestId))
            throw new DomainValidationException("X-Request-Id header is required for cart mutations.");

        var scope = $"cart:{userId}";
        var cached = await idempotency.GetSavedResponseAsync(scope, requestId, ct);
        if (cached is not null)
            return JsonSerializer.Deserialize<CartDto>(cached)!;

        var product = await products.GetByIdAsync(req.Franchise, req.ProductId, ct)
            ?? throw new NotFoundException($"Product '{req.ProductId}' was not found.");

        var cart = await carts.GetByUserIdAsync(userId, ct) ?? new Cart { UserId = userId };
        cart.UpsertItem(product, req.Quantity);
        await carts.SaveAsync(cart, ct);

        var dto = Map(cart);
        await idempotency.SaveResponseAsync(scope, requestId, JsonSerializer.Serialize(dto), ct);
        return dto;
    }

    public async Task<CartDto> RemoveItemAsync(string userId, string requestId, string productId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(requestId))
            throw new DomainValidationException("X-Request-Id header is required for cart mutations.");

        var scope = $"cart:{userId}";
        var cached = await idempotency.GetSavedResponseAsync(scope, requestId, ct);
        if (cached is not null)
            return JsonSerializer.Deserialize<CartDto>(cached)!;

        var cart = await carts.GetByUserIdAsync(userId, ct) ?? new Cart { UserId = userId };
        cart.RemoveItem(productId);
        await carts.SaveAsync(cart, ct);

        var dto = Map(cart);
        await idempotency.SaveResponseAsync(scope, requestId, JsonSerializer.Serialize(dto), ct);
        return dto;
    }

    public async Task<CartDto> AcknowledgeChangesAsync(string userId, CancellationToken ct)
    {
        var cart = await carts.GetByUserIdAsync(userId, ct)
            ?? throw new NotFoundException("Cart not found.");

        var latest = await products.GetByKeysAsync(cart.Lines.Select(l => (l.ProductId, l.Franchise)), ct);
        cart.SyncWithLatestCatalogue(latest);
        cart.AcknowledgeChanges();
        await carts.SaveAsync(cart, ct);

        return Map(cart);
    }

    private static CartDto Map(Cart c) => new(c.UserId, c.Lines, c.TotalInr, c.RequiresPriceOrStockAcknowledgement);
}