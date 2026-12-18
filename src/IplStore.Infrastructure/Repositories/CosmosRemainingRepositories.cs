using System.Net;
using System.Text;
using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Services;
using IplStore.Domain.Entities;
using IplStore.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Azure.Cosmos;

namespace IplStore.Infrastructure.Repositories;

public sealed class AspNetPasswordHasher : IPasswordHasherService
{
    private readonly PasswordHasher<string> _hasher = new();
    public string Hash(string plainPassword) => _hasher.HashPassword("ipl-user", plainPassword);
    public bool Verify(string hashedPassword, string plainPassword) =>
        _hasher.VerifyHashedPassword("ipl-user", hashedPassword, plainPassword) != PasswordVerificationResult.Failed;
}

public sealed class CosmosUserRepository(CosmosDbContext ctx) : IUserRepository
{
    public async Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct)
    {
        var query = new QueryDefinition("SELECT * FROM c WHERE c.email = @email").WithParameter("@email", email);
        using var it = ctx.Users.GetItemQueryIterator<UserDocument>(query, requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(email) });
        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            var doc = page.FirstOrDefault();
            if (doc is not null)
                return new UserAccount(doc.Id, doc.Email, doc.FullName, doc.PasswordHash, doc.RoleIds);
        }
        return null;
    }

    public Task CreateAsync(UserAccount user, CancellationToken ct) =>
        ctx.Users.CreateItemAsync(new UserDocument
        {
            Id = user.Id, Email = user.Email, FullName = user.FullName,
            PasswordHash = user.PasswordHash, RoleIds = user.RoleIds
        }, new PartitionKey(user.Email), cancellationToken: ct);

    public Task UpdateAsync(UserAccount user, CancellationToken ct) =>
        ctx.Users.UpsertItemAsync(new UserDocument
        {
            Id = user.Id, Email = user.Email, FullName = user.FullName,
            PasswordHash = user.PasswordHash, RoleIds = user.RoleIds
        }, new PartitionKey(user.Email), cancellationToken: ct);
}

public sealed class CosmosRoleRepository(CosmosDbContext ctx) : IRoleRepository
{
    public async Task<IReadOnlyList<Role>> GetAllAsync(CancellationToken ct)
    {
        using var it = ctx.Roles.GetItemQueryIterator<RoleDocument>("SELECT * FROM c");
        var list = new List<Role>();
        while (it.HasMoreResults)
        {
            foreach (var d in await it.ReadNextAsync(ct))
                list.Add(new Role(d.Id, d.Name, d.Permissions));
        }
        return list;
    }

    public async Task<IReadOnlyList<Role>> GetByIdsAsync(IEnumerable<string> roleIds, CancellationToken ct)
    {
        var ids = roleIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var query = new QueryDefinition("SELECT * FROM c WHERE ARRAY_CONTAINS(@ids, c.id)").WithParameter("@ids", ids);
        using var it = ctx.Roles.GetItemQueryIterator<RoleDocument>(query);
        var list = new List<Role>();
        while (it.HasMoreResults)
        {
            foreach (var d in await it.ReadNextAsync(ct))
                list.Add(new Role(d.Id, d.Name, d.Permissions));
        }
        return list;
    }

    public async Task<Role?> GetByIdAsync(string id, CancellationToken ct)
    {
        try
        {
            var res = await ctx.Roles.ReadItemAsync<RoleDocument>(id, new PartitionKey(id), cancellationToken: ct);
            return new Role(res.Resource.Id, res.Resource.Name, res.Resource.Permissions);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public Task UpsertAsync(Role role, CancellationToken ct) =>
        ctx.Roles.UpsertItemAsync(new RoleDocument
        {
            Id = role.Id, Name = role.Name, Permissions = role.Permissions.ToList()
        }, new PartitionKey(role.Id), cancellationToken: ct);
}

public sealed class CosmosCartRepository(CosmosDbContext ctx) : ICartRepository
{
    public async Task<Cart?> GetByUserIdAsync(string userId, CancellationToken ct)
    {
        try
        {
            var res = await ctx.Carts.ReadItemAsync<CartDocument>(userId, new PartitionKey(userId), cancellationToken: ct);
            var cart = new Cart { UserId = res.Resource.UserId, ETag = res.ETag };
            foreach (var l in res.Resource.Lines) cart.Lines.Add(l);
            if (res.Resource.RequiresAck) cart.SyncWithLatestCatalogue(new Dictionary<string, Product>());
            return cart;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task SaveAsync(Cart cart, CancellationToken ct)
    {
        var doc = new CartDocument
        {
            Id = cart.UserId, UserId = cart.UserId, Lines = cart.Lines,
            RequiresAck = cart.RequiresPriceOrStockAcknowledgement
        };
        var res = await ctx.Carts.UpsertItemAsync(doc, new PartitionKey(cart.UserId), cancellationToken: ct);
        cart.ETag = res.ETag;
    }
}

public sealed class CosmosOrderRepository(CosmosDbContext ctx) : IOrderRepository
{
    public async Task<Order?> GetByIdAsync(string userId, string orderId, CancellationToken ct)
    {
        try
        {
            var res = await ctx.Orders.ReadItemAsync<OrderDocument>(orderId, new PartitionKey(userId), cancellationToken: ct);
            var d = res.Resource;
            return new Order { Id = d.Id, UserId = d.UserId, CreatedAtUtc = d.CreatedAtUtc, Lines = d.Lines, TotalInr = d.TotalInr };
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public Task CreateAsync(Order order, CancellationToken ct) =>
        ctx.Orders.CreateItemAsync(new OrderDocument
        {
            Id = order.Id, UserId = order.UserId, CreatedAtUtc = order.CreatedAtUtc,
            Lines = order.Lines, TotalInr = order.TotalInr
        }, new PartitionKey(order.UserId), cancellationToken: ct);

    public async Task<PagedResult<Order>> GetUserOrdersAsync(
        string userId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int pageSize, string? continuationToken, CancellationToken ct)
    {
        var sql = new StringBuilder("SELECT * FROM c WHERE c.userId = @userId");
        if (fromUtc.HasValue) sql.Append(" AND c.createdAtUtc >= @from");
        if (toUtc.HasValue) sql.Append(" AND c.createdAtUtc <= @to");
        sql.Append(" ORDER BY c.createdAtUtc DESC");

        var finalDef = new QueryDefinition(sql.ToString()).WithParameter("@userId", userId);
        if (fromUtc.HasValue) finalDef.WithParameter("@from", fromUtc.Value);
        if (toUtc.HasValue) finalDef.WithParameter("@to", toUtc.Value);

        using var it = ctx.Orders.GetItemQueryIterator<OrderDocument>(
            finalDef, continuationToken,
            new QueryRequestOptions { PartitionKey = new PartitionKey(userId), MaxItemCount = Math.Clamp(pageSize, 1, 50) });

        var items = new List<Order>();
        string? next = null;
        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            items.AddRange(page.Select(d => new Order
            {
                Id = d.Id, UserId = d.UserId, CreatedAtUtc = d.CreatedAtUtc, Lines = d.Lines, TotalInr = d.TotalInr
            }));
            next = page.ContinuationToken;
        }
        return new PagedResult<Order>(items, next, next is not null);
    }
}

public sealed class CosmosIdempotencyRepository(CosmosDbContext ctx) : IIdempotencyRepository
{
    public async Task<string?> GetSavedResponseAsync(string scopeKey, string requestId, CancellationToken ct)
    {
        try
        {
            var res = await ctx.IdempotencyRecords.ReadItemAsync<IdempotencyDocument>(
                requestId, new PartitionKey(scopeKey), cancellationToken: ct);
            return res.Resource.ResponseJson;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public Task SaveResponseAsync(string scopeKey, string requestId, string responseJson, CancellationToken ct) =>
        ctx.IdempotencyRecords.UpsertItemAsync(new IdempotencyDocument
        {
            Id = requestId, PartitionKey = scopeKey, ResponseJson = responseJson
        }, new PartitionKey(scopeKey), cancellationToken: ct);
}