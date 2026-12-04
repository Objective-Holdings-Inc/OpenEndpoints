namespace Sample.Orders.Models;

public sealed record GetOrderRequest
{
    public required Guid Id { get; init; }
}
