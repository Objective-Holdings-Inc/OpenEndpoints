namespace Sample.Orders.Models;

public sealed record OrderDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required int Quantity { get; init; }

    public required OrderStatus Status { get; init; }

    public string? Note { get; init; }
}
