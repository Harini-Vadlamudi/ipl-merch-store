using System.Security.Claims;
using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Application.Services;
using IplStore.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IplStore.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("signup")]
    public Task<AuthResponse> Signup([FromBody] SignupRequest req, CancellationToken ct) => auth.SignupAsync(req, ct);

    [HttpPost("login")]
    public Task<AuthResponse> Login([FromBody] LoginRequest req, CancellationToken ct) => auth.LoginAsync(req, ct);
}

[ApiController]
[Route("api/v1/roles")]
[Authorize(Policy = Permissions.RolesManage)]
public sealed class RolesController(RoleManagementService roles) : ControllerBase
{
    [HttpGet("permissions")]
    public IReadOnlyList<string> GetAvailablePermissions() => Permissions.All;

    [HttpGet]
    public Task<IReadOnlyList<Role>> GetRoles(CancellationToken ct) => roles.GetAllRolesAsync(ct);

    [HttpPost]
    public Task<Role> CreateRole([FromBody] CreateRoleRequest req, CancellationToken ct) => roles.CreateRoleAsync(req, ct);

    [HttpPut("{roleId}/permissions")]
    public Task<Role> UpdatePermissions(string roleId, [FromBody] UpdateRolePermissionsRequest req, CancellationToken ct) =>
        roles.UpdateRolePermissionsAsync(roleId, req, ct);

    [HttpPost("assign")]
    public async Task<IActionResult> AssignUserRoles([FromBody] AssignUserRolesRequest req, CancellationToken ct)
    {
        await roles.AssignRolesToUserAsync(req, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/products")]
public sealed class ProductsController(CatalogueService catalogue) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<ProductDto>> Search(
        [FromQuery] string? search,
        [FromQuery] ProductType? type,
        [FromQuery] string? franchise,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? continuationToken = null,
        CancellationToken ct = default) =>
        catalogue.SearchAsync(new ProductQuery(search, type, franchise, pageSize, continuationToken), ct);

    [HttpGet("{franchise}/{id}")]
    public Task<ProductDto> GetById(string franchise, string id, CancellationToken ct) =>
        catalogue.GetByIdAsync(franchise, id, ct);

    [HttpPatch("{franchise}/{id}/price")]
    [Authorize(Policy = Permissions.CatalogueWrite)]
    public Task<ProductDto> UpdatePrice(string franchise, string id, [FromBody] UpdatePriceRequest req, CancellationToken ct) =>
        catalogue.UpdatePriceAsync(franchise, id, req, User.FindFirstValue(ClaimTypes.Email) ?? "admin", ct);

    [HttpPatch("{franchise}/{id}/stock")]
    [Authorize(Policy = Permissions.CatalogueWrite)]
    public Task<ProductDto> AdjustStock(string franchise, string id, [FromBody] UpdateStockRequest req, CancellationToken ct) =>
        catalogue.AdjustStockAsync(franchise, id, req, User.FindFirstValue(ClaimTypes.Email) ?? "admin", ct);

    [HttpPost]
    [Authorize(Policy = Permissions.CatalogueWrite)]
    public async Task<ActionResult<ProductDto>> Create([FromBody] CreateProductRequest req, CancellationToken ct)
    {
        var created = await catalogue.CreateAsync(req, User.FindFirstValue(ClaimTypes.Email) ?? "admin", ct);
        return CreatedAtAction(nameof(GetById), new { franchise = created.Franchise, id = created.Id }, created);
    }
}

[ApiController]
[Route("api/v1/cart")]
[Authorize(Policy = Permissions.CartManage)]
public sealed class CartController(CartService cartService) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new UnauthorizedException("Missing user ID claim.");

    [HttpGet]
    public Task<CartDto> GetCart(CancellationToken ct) => cartService.GetCartAsync(UserId, ct);

    [HttpPut("items")]
    public Task<CartDto> UpsertItem(
        [FromHeader(Name = "X-Request-Id")] string requestId,
        [FromBody] UpsertCartItemRequest req,
        CancellationToken ct) =>
        cartService.UpsertItemAsync(UserId, requestId, req, ct);

    [HttpDelete("items/{productId}")]
    public Task<CartDto> RemoveItem(
        [FromHeader(Name = "X-Request-Id")] string requestId,
        string productId,
        CancellationToken ct) =>
        cartService.RemoveItemAsync(UserId, requestId, productId, ct);

    [HttpPost("acknowledge")]
    public Task<CartDto> AcknowledgeChanges(CancellationToken ct) => cartService.AcknowledgeChangesAsync(UserId, ct);
}

[ApiController]
[Route("api/v1/orders")]
[Authorize]
public sealed class OrdersController(CheckoutService checkout, IOrderRepository orders) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new UnauthorizedException("Missing user ID claim.");

    [HttpPost("checkout")]
    [Authorize(Policy = Permissions.OrdersCheckout)]
    [EnableRateLimiting("checkout-policy")]
    public Task<OrderDto> Checkout([FromBody] CheckoutRequest req, CancellationToken ct) =>
        checkout.CheckoutAsync(UserId, req.OrderId, ct);

    [HttpGet]
    [Authorize(Policy = Permissions.OrdersRead)]
    public async Task<PagedResult<OrderDto>> GetHistory(
        [FromQuery] DateTimeOffset? fromUtc,
        [FromQuery] DateTimeOffset? toUtc,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? continuationToken = null,
        CancellationToken ct = default)
    {
        var page = await orders.GetUserOrdersAsync(UserId, fromUtc, toUtc, pageSize, continuationToken, ct);
        return new PagedResult<OrderDto>(page.Items.Select(OrderDto.FromDomain).ToList(), page.ContinuationToken, page.HasMore);
    }
}
