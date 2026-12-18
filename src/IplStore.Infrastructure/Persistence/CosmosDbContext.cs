using Microsoft.Azure.Cosmos;

namespace IplStore.Infrastructure.Persistence;

public sealed class CosmosDbContext
{
    public CosmosClient Client { get; }
    public string DatabaseName { get; }

    public Container Products => Client.GetContainer(DatabaseName, "Products");
    public Container ProductAudits => Client.GetContainer(DatabaseName, "ProductAudits");
    public Container Carts => Client.GetContainer(DatabaseName, "Carts");
    public Container Orders => Client.GetContainer(DatabaseName, "Orders");
    public Container IdempotencyRecords => Client.GetContainer(DatabaseName, "IdempotencyRecords");
    public Container Users => Client.GetContainer(DatabaseName, "Users");
    public Container Roles => Client.GetContainer(DatabaseName, "Roles");

    public CosmosDbContext(CosmosClient client, string databaseName)
    {
        Client = client ?? throw new ArgumentNullException(nameof(client));
        DatabaseName = !string.IsNullOrWhiteSpace(databaseName)
            ? databaseName
            : throw new ArgumentException("Database name is required.", nameof(databaseName));
    }
}