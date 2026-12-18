// src/IplStore.Infrastructure/Persistence/CosmosDbInitializer.cs
using System.Net;
using IplStore.Application.Services;
using IplStore.Domain.Entities;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IplStore.Infrastructure.Persistence;

public sealed class CosmosDbInitializer(
    CosmosDbContext context,
    IPasswordHasherService hasher,
    ILogger<CosmosDbInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        logger.LogInformation("Initializing Cosmos DB '{Database}'...", context.DatabaseName);

        var dbResponse = await context.Client.CreateDatabaseIfNotExistsAsync(context.DatabaseName, 400, cancellationToken: ct);
        var db = dbResponse.Database;

        var productsProps = new ContainerProperties("Products", "/franchise");
        productsProps.IndexingPolicy.CompositeIndexes.Add([
            new CompositePath { Path = "/name", Order = CompositePathSortOrder.Ascending },
            new CompositePath { Path = "/id", Order = CompositePathSortOrder.Ascending }
        ]);

        await db.CreateContainerIfNotExistsAsync(productsProps, cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("ProductAudits", "/productId"), cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("Carts", "/userId"), cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("Orders", "/userId"), cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("IdempotencyRecords", "/partitionKey") { DefaultTimeToLive = 86400 }, cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("Users", "/email"), cancellationToken: ct);
        await db.CreateContainerIfNotExistsAsync(new ContainerProperties("Roles", "/id"), cancellationToken: ct);

        await SeedRolesAndUsersAsync(ct);
        await SeedProductsAsync(ct);
    }

    private async Task SeedRolesAndUsersAsync(CancellationToken ct)
    {
        var customerRole = new RoleDocument
        {
            Id = "role-customer", Name = "Customer",
            Permissions = [Permissions.CatalogueRead, Permissions.CartManage, Permissions.OrdersCheckout, Permissions.OrdersRead]
        };
        var adminRole = new RoleDocument
        {
            Id = "role-admin", Name = "Admin",
            Permissions = Permissions.All.ToList()
        };

        await context.Roles.UpsertItemAsync(customerRole, new PartitionKey(customerRole.Id), cancellationToken: ct);
        await context.Roles.UpsertItemAsync(adminRole, new PartitionKey(adminRole.Id), cancellationToken: ct);

        var seedUsers = new[]
        {
            new UserDocument { Id = "user-asha", Email = "asha@iplstore.in", FullName = "Asha", PasswordHash = hasher.Hash("Password123!"), RoleIds = ["role-customer"] },
            new UserDocument { Id = "user-ravi", Email = "ravi@iplstore.in", FullName = "Ravi", PasswordHash = hasher.Hash("Password123!"), RoleIds = ["role-customer"] },
            new UserDocument { Id = "user-admin", Email = "admin@iplstore.in", FullName = "Store Admin", PasswordHash = hasher.Hash("Password123!"), RoleIds = ["role-admin"] }
        };

        foreach (var u in seedUsers)
        {
            try { await context.Users.ReadItemAsync<UserDocument>(u.Id, new PartitionKey(u.Email), cancellationToken: ct); }
            catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                await context.Users.CreateItemAsync(u, new PartitionKey(u.Email), cancellationToken: ct);
            }
        }
    }

    private async Task SeedProductsAsync(CancellationToken ct)
    {
        var products = new[]
        {
            new Product("prod-mi-jersey", "MI Jersey", ProductType.Jersey, "Mumbai Indians", "Official Mumbai Indians Match Jersey", 1999.00m, 50, "2026 Official"),
            new Product("prod-csk-cap", "CSK Cap", ProductType.Cap, "Chennai Super Kings", "Official CSK Fan Cap", 499.00m, 100),
            new Product("prod-rcb-flag", "RCB Flag", ProductType.Flag, "Royal Challengers Bengaluru", "Official RCB Stadium Flag", 299.00m, 200),
            new Product("prod-kkr-photo", "KKR Signed Photo", ProductType.SignedPhotograph, "Kolkata Knight Riders", "Limited Edition Signed Squad Photograph", 4999.00m, 2, "Limited Edition (2 total)")
        };

        foreach (var p in products)
        {
            try { await context.Products.ReadItemAsync<ProductDocument>(p.Id, new PartitionKey(p.Franchise), cancellationToken: ct); }
            catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                await context.Products.CreateItemAsync(ProductDocument.FromDomain(p), new PartitionKey(p.Franchise), cancellationToken: ct);
            }
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}