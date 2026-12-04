namespace Sample.Orders.Models;

public sealed record CreateOrderRequest
{
    public required string Name { get; init; }

    public required int Quantity { get; init; }
}
