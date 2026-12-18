using IplStore.Domain.Entities;

namespace IplStore.Application.Contracts;

public sealed record SignupRequest(string Email, string FullName, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record AuthResponse(string AccessToken, string UserId, string Email, string FullName, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);

public sealed record CreateRoleRequest(string Name, IReadOnlyList<string> Permissions);
public sealed record UpdateRolePermissionsRequest(IReadOnlyList<string> Permissions);
public sealed record AssignUserRolesRequest(string Email, IReadOnlyList<string> RoleIds);

public sealed record ProductQuery(string? Search, ProductType? Type, string? Franchise, int PageSize = 10, string? ContinuationToken = null);

// Backwards-compatible v1 contract: includes optional 'editionLabel' & 'totalCount'
public sealed record ProductDto(
    string Id,
    string Name,
    string Type,
    string Franchise,
    string Description,
    decimal PriceInr,
    int StockQuantity,
    bool InStock,
    string ETag,
    string? EditionLabel = null);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    string? ContinuationToken,
    bool HasMore,
    int? TotalCount = null);

public sealed record UpdatePriceRequest(decimal NewPriceInr, string Reason, string ETag);
public sealed record UpdateStockRequest(int Delta, string Reason, string ETag);

public sealed record UpsertCartItemRequest(string ProductId, string Franchise, int Quantity);

public sealed record CheckoutRequest(string OrderId);

public sealed record OrderDto(
    string OrderId,
    string UserId,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<OrderLine> Lines,
    decimal TotalInr)
{
    public static OrderDto FromDomain(Order o) => new(o.Id, o.UserId, o.CreatedAtUtc, o.Lines, o.TotalInr);
}

public sealed record CartDto(
    string UserId,
    IReadOnlyList<CartLine> Lines,
    decimal TotalInr,
    bool RequiresPriceOrStockAcknowledgement)
{
    public static CartDto FromDomain(Cart c) =>
        new(c.UserId, c.Lines, c.TotalInr, c.RequiresPriceOrStockAcknowledgement);
}

public sealed record CreateProductRequest(
    string Name,
    ProductType Type,
    string Franchise,
    string Description,
    decimal PriceInr,
    int InitialStockQuantity,
    string? EditionLabel = null);
