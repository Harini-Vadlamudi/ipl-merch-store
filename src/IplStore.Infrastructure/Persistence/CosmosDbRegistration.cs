using IplStore.Application.Abstractions;
using IplStore.Application.Services;
using IplStore.Infrastructure.Auth;
using IplStore.Infrastructure.Repositories;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;


namespace IplStore.Infrastructure.Persistence;

public static class CosmosDbRegistration
{
    public static IServiceCollection AddCosmosPersistence(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var host = configuration["CosmosDb:Host"] ?? "host.docker.internal";
        var port = configuration.GetValue<int?>("CosmosDb:Port") ?? 8081;
        var accountKey = configuration["CosmosDb:AccountKey"]
            ?? throw new InvalidOperationException("CosmosDb:AccountKey is missing.");
        var databaseName = configuration["CosmosDb:DatabaseName"] ?? "IplMerchStoreDb";

        var endpointUri = new UriBuilder("https", host, port).Uri.ToString();

        services.AddSingleton(_ =>
        {
            var options = new CosmosClientOptions
            {
                SerializerOptions = new CosmosSerializationOptions
                {
                    PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase
                },
                RequestTimeout = TimeSpan.FromSeconds(10),
                MaxRetryAttemptsOnRateLimitedRequests = 5,
                MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(10)
            };

            if (environment.IsDevelopment())
            {
                options.ConnectionMode = ConnectionMode.Gateway;
                options.HttpClientFactory = () =>
                {
                    var handler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback =
                            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    };
                    return new HttpClient(handler);
                };
            }

            return new CosmosClient(endpointUri, accountKey, options);
        });

        services.AddSingleton(sp =>
            new CosmosDbContext(sp.GetRequiredService<CosmosClient>(), databaseName));

        services.AddSingleton<IPasswordHasherService, AspNetPasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IUserRepository, CosmosUserRepository>();
        services.AddScoped<IRoleRepository, CosmosRoleRepository>();
        services.AddScoped<IProductRepository, CosmosProductRepository>();
        services.AddScoped<ICartRepository, CosmosCartRepository>();
        services.AddScoped<IOrderRepository, CosmosOrderRepository>();
        services.AddScoped<IIdempotencyRepository, CosmosIdempotencyRepository>();

        services.AddScoped<AuthService>();
        services.AddScoped<RoleManagementService>();
        services.AddScoped<CatalogueService>();
        services.AddScoped<CartService>();
        services.AddScoped<CheckoutService>();
        services.AddHostedService<CosmosDbInitializer>();
        return services;
    }
}