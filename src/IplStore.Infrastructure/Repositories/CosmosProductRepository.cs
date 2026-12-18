using System.Net;
using System.Text;
using IplStore.Application.Abstractions;
using IplStore.Application.Contracts;
using IplStore.Application.Exceptions;
using IplStore.Domain.Entities;
using IplStore.Infrastructure.Persistence;
using Microsoft.Azure.Cosmos;

namespace IplStore.Infrastructure.Repositories;

public sealed class CosmosProductRepository(CosmosDbContext context) : IProductRepository
{
    public async Task<PagedResult<Product>> SearchAsync(ProductQuery query, CancellationToken ct)
    {
        if (query.PageSize is < 1 or > 50)
            throw new DomainValidationException("PageSize must be between 1 and 50.");

        var sql = new StringBuilder("SELECT * FROM c WHERE 1=1");
        var parameters = new List<(string Name, object Value)>();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            sql.Append(" AND CONTAINS(LOWER(c.name), @search)");
            parameters.Add(("@search", query.Search.Trim().ToLowerInvariant()));
        }

        if (query.Type.HasValue)
        {
            sql.Append(" AND c.type = @type");
            parameters.Add(("@type", query.Type.Value.ToString()));
        }

        if (!string.IsNullOrWhiteSpace(query.Franchise))
        {
            sql.Append(" AND LOWER(c.franchise) = @franchise");
            parameters.Add(("@franchise", query.Franchise.Trim().ToLowerInvariant()));
        }

        sql.Append(" ORDER BY c.name ASC, c.id ASC");

        var definition = new QueryDefinition(sql.ToString());
        foreach (var (name, value) in parameters)
            definition.WithParameter(name, value);

        var requestOptions = new QueryRequestOptions
        {
            MaxItemCount = query.PageSize,
            PartitionKey = !string.IsNullOrWhiteSpace(query.Franchise)
                ? new PartitionKey(query.Franchise.Trim())
                : null // Single-partition when franchise is filtered; cross-partition otherwise
        };

        using var iterator = context.Products.GetItemQueryIterator<ProductDocument>(
            definition,
            query.ContinuationToken,
            requestOptions);

        var items = new List<Product>();
        string? nextToken = null;

        if (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            items.AddRange(page.Select(d => d.ToDomain()));
            nextToken = page.ContinuationToken;
        }

        return new PagedResult<Product>(items, nextToken, nextToken is not null);
    }

    public async Task<Product?> GetByIdAsync(string franchise, string productId, CancellationToken ct)
    {
        try
        {
            var response = await context.Products.ReadItemAsync<ProductDocument>(
                productId, new PartitionKey(franchise), cancellationToken: ct);
            return response.Resource.ToDomain();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyDictionary<string, Product>> GetByIdsAsync(IEnumerable<string> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<string, Product>();

        var query = new QueryDefinition("SELECT * FROM c WHERE ARRAY_CONTAINS(@ids, c.id)")
            .WithParameter("@ids", ids);

        using var iterator = context.Products.GetItemQueryIterator<ProductDocument>(query);
        var map = new Dictionary<string, Product>();

        while (iterator.HasMoreResults)
        {
            var batch = await iterator.ReadNextAsync(ct);
            foreach (var doc in batch)
                map[doc.Id] = doc.ToDomain();
        }
        return map;
    }

    public async Task UpdateWithOptimisticConcurrencyAsync(Product product, ProductAuditEntry audit, CancellationToken ct)
    {
        var doc = ProductDocument.FromDomain(product);
        try
        {
            var response = await context.Products.ReplaceItemAsync(
                doc,
                doc.Id,
                new PartitionKey(doc.Franchise),
                new ItemRequestOptions { IfMatchEtag = product.ETag },
                ct);

            product.ETag = response.ETag;
            await context.ProductAudits.CreateItemAsync(audit, new PartitionKey(audit.ProductId), cancellationToken: ct);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new ConcurrencyConflictException($"Concurrency conflict updating '{product.Name}'. Refresh and retry.");
        }
    }

    public async Task CreateAsync(Product product, ProductAuditEntry initialAudit, CancellationToken ct)
    {
        var doc = ProductDocument.FromDomain(product);
        var response = await context.Products.CreateItemAsync(
            doc, new PartitionKey(doc.Franchise), cancellationToken: ct);
        product.ETag = response.ETag;

        await context.ProductAudits.CreateItemAsync(
            initialAudit, new PartitionKey(initialAudit.ProductId), cancellationToken: ct);
    }

    // Fast parallel point-reads (1 RU per item, zero cross-partition scans)
    public async Task<IReadOnlyDictionary<string, Product>> GetByKeysAsync(
        IEnumerable<(string ProductId, string Franchise)> keys, CancellationToken ct)
    {
        var distinctKeys = keys.Distinct().ToList();
        if (distinctKeys.Count == 0) return new Dictionary<string, Product>();

        var tasks = distinctKeys.Select(k => GetByIdAsync(k.Franchise, k.ProductId, ct));
        var results = await Task.WhenAll(tasks);

        return results
            .Where(p => p is not null)
            .ToDictionary(p => p!.Id, p => p!);
    }
}