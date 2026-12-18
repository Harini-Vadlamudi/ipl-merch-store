// src/IplStore.Api/Middleware/GlobalExceptionHandler.cs
using IplStore.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace IplStore.Api.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            DomainValidationException => (StatusCodes.Status400BadRequest, "Validation Failed"),
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid Argument"),
            InvalidOperationException => (StatusCodes.Status400BadRequest, "Business Rule Violation"),
            UnauthorizedException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            NotFoundException => (StatusCodes.Status404NotFound, "Resource Not Found"),
            CartConflictException => (StatusCodes.Status409Conflict, "Cart Requires Price/Stock Confirmation"),
            CheckoutStockFailureException => (StatusCodes.Status409Conflict, "Insufficient Stock for Checkout"),
            ConcurrencyConflictException => (StatusCodes.Status412PreconditionFailed, "Optimistic Concurrency Conflict"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected Server Error")
        };

        logger.LogWarning(exception, "Handled error {Status} ({Title}) | CorrelationId: {CorrelationId}",
            status, title, context.TraceIdentifier);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status == 500 ? "An unexpected error occurred." : exception.Message,
            Instance = context.Request.Path
        };
        problem.Extensions["correlationId"] = context.TraceIdentifier;

        if (exception is CartConflictException cartEx)
            problem.Extensions["updatedCart"] = cartEx.UpdatedCart;
        if (exception is CheckoutStockFailureException stockEx)
            problem.Extensions["failingLines"] = stockEx.FailingLines;

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(problem, ct);
        return true;
    }
}
