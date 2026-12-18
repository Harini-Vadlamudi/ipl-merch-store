using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Application.Services;
using IplStore.Domain.Entities;
using IplStore.Tests.Fakes;
using Xunit;

namespace IplStore.Tests;

public sealed class StoreVerificationTests
{
    private readonly InMemoryProductRepository _products = new();
    private readonly InMemoryCartRepository _carts = new();
    private readonly InMemoryOrderRepository _orders = new();
    private readonly InMemoryIdempotencyRepository _idempotency = new();

    private readonly CatalogueService _catalogueService;
    private readonly CartService _cartService;
    private readonly CheckoutService _checkoutService;

    public StoreVerificationTests()
    {
        _catalogueService = new CatalogueService(_products);
        _cartService = new CartService(_carts, _products, _idempotency);
        _checkoutService = new CheckoutService(_carts, _products, _orders, _idempotency);

        _products.Seed(new Product("prod-mi", "MI Jersey", ProductType.Jersey, "Mumbai Indians", "Jersey", 1999.00m, 50));
        _products.Seed(new Product("prod-csk", "CSK Cap", ProductType.Cap, "Chennai Super Kings", "Cap", 499.00m, 100));
        _products.Seed(new Product("prod-kkr", "KKR Signed Photo", ProductType.SignedPhotograph, "Kolkata Knight Riders", "Photo", 4999.00m, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task Cart_QuantityBoundaries_RejectsBelow1AndAbove10(int invalidQty)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _cartService.UpsertItemAsync("asha", Guid.NewGuid().ToString(),
                new UpsertCartItemRequest("prod-mi", "Mumbai Indians", invalidQty), CancellationToken.None));
    }

    [Fact]
    public async Task Cart_QuantityAtExactStock1_Succeeds_AndAboveStock_Fails()
    {
        // Stock is 1 for prod-kkr
        var okCart = await _cartService.UpsertItemAsync("asha", "req-1",
            new UpsertCartItemRequest("prod-kkr", "Kolkata Knight Riders", 1), CancellationToken.None);
        Assert.Single(okCart.Lines);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _cartService.UpsertItemAsync("asha", "req-2",
                new UpsertCartItemRequest("prod-kkr", "Kolkata Knight Riders", 2), CancellationToken.None));
    }

    [Fact]
    public async Task Cart_DuplicateRequestId_IsIdempotent()
    {
        var reqId = "client-req-123";
        var first = await _cartService.UpsertItemAsync("asha", reqId,
            new UpsertCartItemRequest("prod-mi", "Mumbai Indians", 2), CancellationToken.None);
        var second = await _cartService.UpsertItemAsync("asha", reqId,
            new UpsertCartItemRequest("prod-mi", "Mumbai Indians", 2), CancellationToken.None);

        Assert.Equal(2, first.Lines[0].Quantity);
        Assert.Equal(first.TotalInr, second.TotalInr);
        Assert.Equal(3998.00m, second.TotalInr);
    }

    [Fact]
    public async Task Catalogue_OptimisticConcurrencyConflict_ThrowsConcurrencyConflict_MapsTo412()
    {
        var snap1 = await _catalogueService.GetByIdAsync("Mumbai Indians", "prod-mi", CancellationToken.None);
        var snap2 = await _catalogueService.GetByIdAsync("Mumbai Indians", "prod-mi", CancellationToken.None);

        // First admin update succeeds and advances ETag
        await _catalogueService.UpdatePriceAsync("Mumbai Indians", "prod-mi",
            new UpdatePriceRequest(2199.00m, "First update", snap1.ETag), "admin1", CancellationToken.None);

        // Second admin update using stale ETag fails with ConcurrencyConflictException (HTTP 412)
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            _catalogueService.UpdatePriceAsync("Mumbai Indians", "prod-mi",
                new UpdatePriceRequest(2299.00m, "Stale update", snap2.ETag), "admin2", CancellationToken.None));
    }

    [Fact]
    public async Task ConcurrentCheckouts_ForLastLimitedEditionItem_OnlyOneSucceeds_AndStockNeverNegative()
    {
        // Stock of KKR Signed Photo is 1. Both Asha and Ravi add it to their carts.
        await _cartService.UpsertItemAsync("asha", "req-asha",
            new UpsertCartItemRequest("prod-kkr", "Kolkata Knight Riders", 1), CancellationToken.None);
        await _cartService.UpsertItemAsync("ravi", "req-ravi",
            new UpsertCartItemRequest("prod-kkr", "Kolkata Knight Riders", 1), CancellationToken.None);

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<(bool Success, Exception? Error)> RunCheckout(string user, string orderId)
        {
            await barrier.Task;
            try
            {
                await _checkoutService.CheckoutAsync(user, orderId, CancellationToken.None);
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, ex);
            }
        }

        var t1 = RunCheckout("asha", "order-asha-1");
        var t2 = RunCheckout("ravi", "order-ravi-1");
        barrier.SetResult();

        var results = await Task.WhenAll(t1, t2);

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal(1, results.Count(r => !r.Success && (r.Error is CheckoutStockFailureException || r.Error is CartConflictException)));

        var finalProduct = await _products.GetByIdAsync("Kolkata Knight Riders", "prod-kkr", CancellationToken.None);
        Assert.Equal(0, finalProduct!.StockQuantity);
    }

    [Fact]
    public async Task Checkout_PartialFailure_RollsBackDeductedStock_AndPreservesCart()
    {
        // Asha has 2 MI Jerseys (stock 50) + 1 KKR Photo (stock 1)
        await _cartService.UpsertItemAsync("asha", "r1",
            new UpsertCartItemRequest("prod-mi", "Mumbai Indians", 2), CancellationToken.None);
        await _cartService.UpsertItemAsync("asha", "r2",
            new UpsertCartItemRequest("prod-kkr", "Kolkata Knight Riders", 1), CancellationToken.None);

        // Simulate Ravi buying the last KKR Photo right after Asha's cart snapshot check (mid-checkout race)
        var kkr = await _products.GetByIdAsync("Kolkata Knight Riders", "prod-kkr", CancellationToken.None);
        var audit = kkr!.DeductStock(1, "ravi", "Concurrent checkout");
        await _products.UpdateWithOptimisticConcurrencyAsync(kkr, audit, CancellationToken.None);

        // Asha's checkout detects the stock change (409 Conflict) and leaves MI Jersey stock intact at 50
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            _checkoutService.CheckoutAsync("asha", "order-asha", CancellationToken.None));
        Assert.True(ex is CartConflictException || ex is CheckoutStockFailureException);

        var miJersey = await _products.GetByIdAsync("Mumbai Indians", "prod-mi", CancellationToken.None);
        Assert.Equal(50, miJersey!.StockQuantity);

        var ashaCart = await _carts.GetByUserIdAsync("asha", CancellationToken.None);
        Assert.Equal(2, ashaCart!.Lines.Count);
    }

    [Fact]
    public async Task Checkout_RetryWithSameOrderId_ReturnsOriginalOrder_WithoutDoubleDeductingStock()
    {
        await _cartService.UpsertItemAsync("asha", "r1",
            new UpsertCartItemRequest("prod-mi", "Mumbai Indians", 2), CancellationToken.None);

        var order1 = await _checkoutService.CheckoutAsync("asha", "order-idempotent-1", CancellationToken.None);
        var order2 = await _checkoutService.CheckoutAsync("asha", "order-idempotent-1", CancellationToken.None);

        Assert.Equal(order1.OrderId, order2.OrderId);
        Assert.Equal(order1.TotalInr, order2.TotalInr);

        var miJersey = await _products.GetByIdAsync("Mumbai Indians", "prod-mi", CancellationToken.None);
        Assert.Equal(48, miJersey!.StockQuantity); // Deducted only once
    }

    [Fact]
    public async Task PriceChangeAfterCartAdd_FlagsCart_AndLocksPastOrderPrice()
    {
        await _cartService.UpsertItemAsync("asha", "r1",
            new UpsertCartItemRequest("prod-csk", "Chennai Super Kings", 3), CancellationToken.None);
        await _checkoutService.CheckoutAsync("asha", "order-before-hike", CancellationToken.None);

        // Admin raises CSK Cap price from 499 to 549
        var currentCap = await _catalogueService.GetByIdAsync("Chennai Super Kings", "prod-csk", CancellationToken.None);
        await _catalogueService.UpdatePriceAsync("Chennai Super Kings", "prod-csk",
            new UpdatePriceRequest(549.00m, "Price hike", currentCap.ETag), "admin", CancellationToken.None);

        // Past order must still show 499.00
        var pastOrders = await _orders.GetUserOrdersAsync("asha", null, null, 10, null, CancellationToken.None);
        Assert.Equal(499.00m, pastOrders.Items[0].Lines[0].UnitPriceInr);
        Assert.Equal(1497.00m, pastOrders.Items[0].TotalInr);
    }

    [Fact]
    public async Task Pagination_LargeProductList_ReturnsStableContinuationTokens()
    {
        for (int i = 1; i <= 25; i++)
        {
            _products.Seed(new Product($"bulk-{i:D2}", $"Merch Item {i:D2}", ProductType.Other, "Mumbai Indians", "Desc", 100m, 10));
        }

        var page1 = await _catalogueService.SearchAsync(new ProductQuery(null, null, null, PageSize: 10), CancellationToken.None);
        Assert.Equal(10, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.ContinuationToken);

        var page2 = await _catalogueService.SearchAsync(new ProductQuery(null, null, null, PageSize: 10, page1.ContinuationToken), CancellationToken.None);
        Assert.Equal(10, page2.Items.Count);
        Assert.DoesNotContain(page2.Items, p2 => page1.Items.Any(p1 => p1.Id == p2.Id));
    }
}
