using System.Diagnostics;
using IplStore.Api.Observability;

namespace IplStore.Api.Middleware;

public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    private const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
            correlationId = Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using var activity = StoreTelemetry.ActivitySource.StartActivity($"{context.Request.Method} {context.Request.Path}");
        activity?.SetTag("correlation.id", correlationId);
        activity?.SetTag("http.method", context.Request.Method);
        activity?.SetTag("http.path", context.Request.Path.Value);

        var sw = Stopwatch.StartNew();

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            try
            {
                await next(context);
            }
            finally
            {
                sw.Stop();
                var status = context.Response.StatusCode;
                activity?.SetTag("http.status_code", status);

                var tags = new TagList
                {
                    { "method", context.Request.Method },
                    { "path", context.Request.Path.Value ?? "/" },
                    { "status", status }
                };

                StoreTelemetry.HttpRequestsTotal.Add(1, tags);
                StoreTelemetry.HttpRequestDurationMs.Record(sw.Elapsed.TotalMilliseconds, tags);

                if (status is 409 or 412)
                    StoreTelemetry.ConcurrencyConflictsTotal.Add(1, tags);

                logger.LogInformation(
                    "HTTP {Method} {Path} responded {StatusCode} in {DurationMs:F1}ms",
                    context.Request.Method, context.Request.Path, status, sw.Elapsed.TotalMilliseconds);
            }
        }
    }
}
