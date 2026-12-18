namespace IplStore.Application.Exceptions;

public sealed class DomainValidationException(string message) : Exception(message);
public sealed class NotFoundException(string message) : Exception(message);
public sealed class ConcurrencyConflictException(string message) : Exception(message);
public sealed class UnauthorizedException(string message) : Exception(message);

public sealed class CartConflictException(string message, object updatedCart) : Exception(message)
{
    public object UpdatedCart { get; } = updatedCart;
}

public sealed class CheckoutStockFailureException(string message, IReadOnlyList<string> failingLines) : Exception(message)
{
    public IReadOnlyList<string> FailingLines { get; } = failingLines;
}