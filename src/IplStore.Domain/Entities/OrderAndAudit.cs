namespace IplStore.Domain.Entities;

public sealed class Order
{
    public string Id { get; init; } = string.Empty; // Client-generated OrderId
    public string UserId { get; init; } = string.Empty; // Partition Key: /userId
    public DateTimeOffset CreatedAtUtc { get; init; }
    public List<OrderLine> Lines { get; init; } = new();
    public decimal TotalInr { get; init; }

    public static Order Create(string orderId, string userId, IEnumerable<CartLine> cartLines, DateTimeOffset utcNow)
    {
        var lines = cartLines.Select(l => new OrderLine
        {
            ProductId = l.ProductId,
            ProductName = l.ProductName, // Snapshot name at purchase time
            Franchise = l.Franchise,
            Quantity = l.Quantity,
            UnitPriceInr = l.UnitPriceInr, // Snapshot price at purchase time
            LineTotalInr = l.UnitPriceInr * l.Quantity
        }).ToList();

        return new Order
        {
            Id = orderId,
            UserId = userId,
            CreatedAtUtc = utcNow,
            Lines = lines,
            TotalInr = lines.Sum(x => x.LineTotalInr)
        };
    }
}

public sealed class OrderLine
{
    public string ProductId { get; init; } = string.Empty;
    public string ProductName { get; init; } = string.Empty;
    public string Franchise { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPriceInr { get; init; }
    public decimal LineTotalInr { get; init; }
}

public sealed class ProductAuditEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string ProductId { get; init; } = string.Empty; // Partition Key: /productId
    public string Franchise { get; init; } = string.Empty;
    public string FieldChanged { get; init; } = string.Empty; // "PriceInr" or "StockQuantity"
    public string OldValue { get; init; } = string.Empty;
    public string NewValue { get; init; } = string.Empty;
    public string ChangedBy { get; init; } = string.Empty;
    public DateTimeOffset ChangedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public string Reason { get; init; } = string.Empty;

    public static ProductAuditEntry ForPriceChange(string productId, string franchise, decimal oldVal, decimal newVal, string by, string reason) =>
        new() { ProductId = productId, Franchise = franchise, FieldChanged = "PriceInr", OldValue = oldVal.ToString("F2"), NewValue = newVal.ToString("F2"), ChangedBy = by, Reason = reason };

    public static ProductAuditEntry ForStockChange(string productId, string franchise, int oldVal, int newVal, string by, string reason) =>
        new() { ProductId = productId, Franchise = franchise, FieldChanged = "StockQuantity", OldValue = oldVal.ToString(), NewValue = newVal.ToString(), ChangedBy = by, Reason = reason };
}