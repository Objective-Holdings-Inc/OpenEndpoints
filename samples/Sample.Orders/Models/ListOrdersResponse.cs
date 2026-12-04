namespace Sample.Orders.Models;

public sealed record ListOrdersResponse
{
    public required IReadOnlyList<OrderDto> Items { get; init; }
}
