namespace IplStore.Domain.Entities;

public sealed class Cart
{
    public const int MaxQuantityPerLine = 10;

    public string Id => UserId;
    public string UserId { get; init; } = string.Empty; // Partition Key: /userId
    public List<CartLine> Lines { get; private set; } = new();
    public bool RequiresPriceOrStockAcknowledgement { get; private set; }
    public string ETag { get; set; } = string.Empty;

    public decimal TotalInr => Lines.Sum(l => l.UnitPriceInr * l.Quantity);

    public void UpsertItem(Product product, int quantity)
    {
        if (quantity < 1 || quantity > MaxQuantityPerLine)
            throw new ArgumentOutOfRangeException(nameof(quantity), $"Quantity must be between 1 and {MaxQuantityPerLine}.");
        if (quantity > product.StockQuantity)
            throw new InvalidOperationException($"Only {product.StockQuantity} units available for {product.Name}.");

        var existing = Lines.FirstOrDefault(l => l.ProductId == product.Id);
        if (existing is null)
        {
            Lines.Add(new CartLine
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Franchise = product.Franchise,
                Quantity = quantity,
                UnitPriceInr = product.PriceInr,
                LastKnownStock = product.StockQuantity
            });
        }
        else
        {
            existing.Quantity = quantity;
            existing.UnitPriceInr = product.PriceInr;
            existing.LastKnownStock = product.StockQuantity;
            existing.HasPriceChanged = false;
            existing.HasStockWarning = false;
            existing.WarningMessage = null;
        }
    }

    public void RemoveItem(string productId)
    {
        Lines.RemoveAll(l => l.ProductId == productId);
    }

    public bool SyncWithLatestCatalogue(IReadOnlyDictionary<string, Product> currentProducts)
    {
        bool anyChange = false;
        foreach (var line in Lines)
        {
            if (!currentProducts.TryGetValue(line.ProductId, out var latest))
            {
                line.HasStockWarning = true;
                line.WarningMessage = "Product is no longer available.";
                anyChange = true;
                continue;
            }

            if (latest.PriceInr != line.UnitPriceInr)
            {
                line.HasPriceChanged = true;
                line.PreviousUnitPriceInr = line.UnitPriceInr;
                line.UnitPriceInr = latest.PriceInr;
                anyChange = true;
            }

            if (latest.StockQuantity < line.Quantity)
            {
                line.HasStockWarning = true;
                line.WarningMessage = $"Only {latest.StockQuantity} left in stock.";
                anyChange = true;
            }
        }

        RequiresPriceOrStockAcknowledgement = anyChange;
        return anyChange;
    }

    public void AcknowledgeChanges() => RequiresPriceOrStockAcknowledgement = false;

    public void Clear()
    {
        Lines.Clear();
        RequiresPriceOrStockAcknowledgement = false;
    }
}

public sealed class CartLine
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Franchise { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPriceInr { get; set; }
    public decimal? PreviousUnitPriceInr { get; set; }
    public int LastKnownStock { get; set; }
    public bool HasPriceChanged { get; set; }
    public bool HasStockWarning { get; set; }
    public string? WarningMessage { get; set; }
}