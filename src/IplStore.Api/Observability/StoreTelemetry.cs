using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace IplStore.Api.Observability;

public static class StoreTelemetry
{
    public const string ServiceName = "IplStore.Api";

    // Distributed Tracing Hook (OpenTelemetry-compatible)
    public static readonly ActivitySource ActivitySource = new(ServiceName, "1.0.0");

    // Metrics Hooks (consumable via dotnet-counters, Prometheus, or OpenTelemetry)
    public static readonly Meter Meter = new(ServiceName, "1.0.0");

    public static readonly Counter<long> HttpRequestsTotal =
        Meter.CreateCounter<long>("iplstore.http.requests", unit: "{request}", description: "Total HTTP requests processed");

    public static readonly Histogram<double> HttpRequestDurationMs =
        Meter.CreateHistogram<double>("iplstore.http.request.duration", unit: "ms", description: "HTTP request latency in milliseconds");

    public static readonly Counter<long> ConcurrencyConflictsTotal =
        Meter.CreateCounter<long>("iplstore.concurrency.conflicts", unit: "{conflict}", description: "Total 409/412 concurrency and stock conflicts");
}
