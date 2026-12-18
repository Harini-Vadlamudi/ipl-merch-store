namespace IplStore.Domain.Entities;

public enum ProductType
{
    Jersey,
    Cap,
    Flag,
    SignedPhotograph,
    Other
}

public sealed class Product
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; private set; } = string.Empty;
    public ProductType Type { get; private set; }
    public string Franchise { get; private set; } = string.Empty; // Partition Key: /franchise
    public string Description { get; private set; } = string.Empty;
    public decimal PriceInr { get; private set; }
    public int StockQuantity { get; private set; }
    public bool IsLimitedEdition => Type == ProductType.SignedPhotograph;

    // Optional backwards-compatible v1 field
    public string? EditionLabel { get; private set; }

    // Cosmos DB _etag for optimistic concurrency
    public string ETag { get; set; } = string.Empty;

    public Product(
        string id,
        string name,
        ProductType type,
        string franchise,
        string description,
        decimal priceInr,
        int stockQuantity,
        string? editionLabel = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Product name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(franchise))
            throw new ArgumentException("Franchise is required.", nameof(franchise));
        if (priceInr < 0 || decimal.Round(priceInr, 2) != priceInr)
            throw new ArgumentException("Price must be non-negative in INR with at most two decimal places.", nameof(priceInr));
        if (stockQuantity < 0)
            throw new ArgumentException("Stock quantity cannot be negative.", nameof(stockQuantity));

        Id = id;
        Name = name.Trim();
        Type = type;
        Franchise = franchise.Trim();
        Description = description.Trim();
        PriceInr = priceInr;
        StockQuantity = stockQuantity;
        EditionLabel = editionLabel;
    }

    public ProductAuditEntry UpdatePrice(decimal newPriceInr, string changedBy, string reason)
    {
        if (newPriceInr < 0 || decimal.Round(newPriceInr, 2) != newPriceInr)
            throw new ArgumentException("Price must be non-negative in INR with at most two decimal places.", nameof(newPriceInr));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An audit reason is required for price updates.", nameof(reason));

        var oldPrice = PriceInr;
        PriceInr = newPriceInr;

        return ProductAuditEntry.ForPriceChange(Id, Franchise, oldPrice, newPriceInr, changedBy, reason);
    }

    public ProductAuditEntry AdjustStock(int delta, string changedBy, string reason)
    {
        if (delta == 0)
            throw new ArgumentException("Stock adjustment delta cannot be zero.", nameof(delta));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An audit reason is required for stock adjustments.", nameof(reason));

        var updatedStock = StockQuantity + delta;
        if (updatedStock < 0)
            throw new InvalidOperationException($"Stock for '{Name}' cannot go below zero. Current: {StockQuantity}, Delta: {delta}.");

        var oldStock = StockQuantity;
        StockQuantity = updatedStock;

        return ProductAuditEntry.ForStockChange(Id, Franchise, oldStock, StockQuantity, changedBy, reason);
    }

    public ProductAuditEntry DeductStock(int quantity, string changedBy, string reason)
    {
        if (quantity <= 0)
            throw new ArgumentException("Deduction quantity must be positive.", nameof(quantity));
        if (StockQuantity < quantity)
            throw new InvalidOperationException($"Insufficient stock for '{Name}'. Available: {StockQuantity}, Requested: {quantity}.");

        var oldStock = StockQuantity;
        StockQuantity -= quantity;

        return ProductAuditEntry.ForStockChange(Id, Franchise, oldStock, StockQuantity, changedBy, reason);
    }

    public ProductAuditEntry Restock(int quantity, string changedBy, string reason)
    {
        if (quantity <= 0)
            throw new ArgumentException("Restock quantity must be positive.", nameof(quantity));

        var oldStock = StockQuantity;
        StockQuantity += quantity;

        return ProductAuditEntry.ForStockChange(Id, Franchise, oldStock, StockQuantity, changedBy, reason);
    }

    public static string NormalizeFranchise(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Franchise is required.", nameof(raw));

        var cleaned = raw.Trim();
        return KnownFranchises.FirstOrDefault(f => f.Equals(cleaned, StringComparison.OrdinalIgnoreCase))
            ?? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cleaned.ToLowerInvariant());
    }

    public static readonly IReadOnlyList<string> KnownFranchises =
    [
        "Chennai Super Kings",
        "Mumbai Indians",
        "Royal Challengers Bengaluru",
        "Kolkata Knight Riders",
        "Sunrisers Hyderabad",
        "Rajasthan Royals",
        "Delhi Capitals",
        "Punjab Kings",
        "Gujarat Titans",
        "Lucknow Super Giants"
    ];

}