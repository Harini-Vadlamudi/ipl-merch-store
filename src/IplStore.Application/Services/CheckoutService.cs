using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Domain.Entities;

namespace IplStore.Application.Services;

public sealed class CheckoutService
{
    private readonly ICartRepository _carts;
    private readonly IProductRepository _products;
    private readonly IOrderRepository _orders;
    private readonly IIdempotencyRepository _idempotency;

    public CheckoutService(
        ICartRepository carts,
        IProductRepository products,
        IOrderRepository orders,
        IIdempotencyRepository idempotency)
    {
        _carts = carts;
        _products = products;
        _orders = orders;
        _idempotency = idempotency;
    }

    public async Task<OrderDto> CheckoutAsync(string userId, string orderId, CancellationToken ct)
    {
        // 1. Idempotency check: retried checkout returns the exact original order
        var existingOrder = await _orders.GetByIdAsync(userId, orderId, ct);
        if (existingOrder is not null)
            return OrderDto.FromDomain(existingOrder);

        var cart = await _carts.GetByUserIdAsync(userId, ct)
            ?? throw new NotFoundException($"Cart for user '{userId}' was not found.");

        if (cart.Lines.Count == 0)
            throw new DomainValidationException("Cannot checkout an empty cart.");

        // 2. Load latest products and validate price/stock snapshot before deducting anything
        var latestProducts = await _products.GetByKeysAsync(cart.Lines.Select(l => (l.ProductId, l.Franchise)), ct);
        if (cart.SyncWithLatestCatalogue(latestProducts) || cart.RequiresPriceOrStockAcknowledgement)
        {
            await _carts.SaveAsync(cart, ct);
            throw new CartConflictException(
                "Cart prices or stock levels changed since items were added. Review and accept the updated cart before checkout.",
                CartDto.FromDomain(cart));
        }

        // 3. Deduct stock per item with optimistic concurrency (_etag) + rollback on partial failure
        var deductedItems = new List<(Product Product, int Quantity)>();
        var failingLines = new List<string>();

        foreach (var line in cart.Lines)
        {
            bool lineSucceeded = false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var current = await _products.GetByIdAsync(line.Franchise, line.ProductId, ct);
                if (current is null || current.StockQuantity < line.Quantity)
                {
                    failingLines.Add($"{line.ProductName} (requested {line.Quantity}, available {current?.StockQuantity ?? 0})");
                    break;
                }

                try
                {
                    var audit = current.DeductStock(line.Quantity, userId, $"Order {orderId}");
                    await _products.UpdateWithOptimisticConcurrencyAsync(current, audit, ct);
                    deductedItems.Add((current, line.Quantity));
                    lineSucceeded = true;
                    break;
                }
                catch (ConcurrencyConflictException) when (attempt < 2)
                {
                    // Another buyer modified this product concurrently; reload fresh ETag and re-check stock
                }
            }

            if (!lineSucceeded)
            {
                // Compensating rollback: restore any stock already deducted in this checkout
                await CompensateStockAsync(deductedItems, userId, orderId, ct);
                throw new CheckoutStockFailureException(
                    "One or more items could not be fulfilled. No stock was deducted and your cart was preserved.",
                    failingLines);
            }
        }

        // 4. Persist immutable Order snapshot (UTC timestamp, locked unit prices) & clear Cart
        var order = Order.Create(orderId, userId, cart.Lines, DateTimeOffset.UtcNow);
        await _orders.CreateAsync(order, ct);

        cart.Clear();
        await _carts.SaveAsync(cart, ct);

        return OrderDto.FromDomain(order);
    }

    private async Task CompensateStockAsync(
        List<(Product Product, int Quantity)> deductedItems,
        string userId,
        string orderId,
        CancellationToken ct)
    {
        foreach (var (product, qty) in deductedItems)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var fresh = await _products.GetByIdAsync(product.Franchise, product.Id, ct);
                if (fresh is null) break;

                try
                {
                    var audit = fresh.Restock(qty, userId, $"Rollback failed Order {orderId}");
                    await _products.UpdateWithOptimisticConcurrencyAsync(fresh, audit, ct);
                    break;
                }
                catch (ConcurrencyConflictException)
                {
                    // Retry compensation with latest ETag
                }
            }
        }
    }
}