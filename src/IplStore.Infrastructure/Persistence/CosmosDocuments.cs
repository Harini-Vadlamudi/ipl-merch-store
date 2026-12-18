using IplStore.Domain.Entities;
using Newtonsoft.Json;

namespace IplStore.Infrastructure.Persistence;

public sealed class ProductDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("name")] public string Name { get; set; } = string.Empty;
    [JsonProperty("type")] public string Type { get; set; } = string.Empty;
    [JsonProperty("franchise")] public string Franchise { get; set; } = string.Empty;
    [JsonProperty("description")] public string Description { get; set; } = string.Empty;
    [JsonProperty("priceInr")] public decimal PriceInr { get; set; }
    [JsonProperty("stockQuantity")] public int StockQuantity { get; set; }
    [JsonProperty("editionLabel")] public string? EditionLabel { get; set; }
    [JsonProperty("_etag")] public string ETag { get; set; } = string.Empty;

    public static ProductDocument FromDomain(Product p) => new()
    {
        Id = p.Id, Name = p.Name, Type = p.Type.ToString(), Franchise = p.Franchise,
        Description = p.Description, PriceInr = p.PriceInr, StockQuantity = p.StockQuantity,
        EditionLabel = p.EditionLabel, ETag = p.ETag
    };

    public Product ToDomain() => new(
        Id, Name, Enum.Parse<ProductType>(Type), Franchise, Description, PriceInr, StockQuantity, EditionLabel)
    { ETag = ETag };
}

public sealed class CartDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("userId")] public string UserId { get; set; } = string.Empty;
    [JsonProperty("lines")] public List<CartLine> Lines { get; set; } = new();
    [JsonProperty("requiresPriceOrStockAcknowledgement")] public bool RequiresAck { get; set; }
    [JsonProperty("_etag")] public string ETag { get; set; } = string.Empty;
}

public sealed class OrderDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("userId")] public string UserId { get; set; } = string.Empty;
    [JsonProperty("createdAtUtc")] public DateTimeOffset CreatedAtUtc { get; set; }
    [JsonProperty("lines")] public List<OrderLine> Lines { get; set; } = new();
    [JsonProperty("totalInr")] public decimal TotalInr { get; set; }
}

public sealed class IdempotencyDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("partitionKey")] public string PartitionKey { get; set; } = string.Empty;
    [JsonProperty("responseJson")] public string ResponseJson { get; set; } = string.Empty;
    [JsonProperty("ttl")] public int Ttl { get; set; } = 86400; // 24-hour cleanup
}

public sealed class UserDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("email")] public string Email { get; set; } = string.Empty;
    [JsonProperty("fullName")] public string FullName { get; set; } = string.Empty;
    [JsonProperty("passwordHash")] public string PasswordHash { get; set; } = string.Empty;
    [JsonProperty("roleIds")] public List<string> RoleIds { get; set; } = new();
}

public sealed class RoleDocument
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;
    [JsonProperty("name")] public string Name { get; set; } = string.Empty;
    [JsonProperty("permissions")] public List<string> Permissions { get; set; } = new();
}