// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace Sample.Orders.Models;

public sealed record OrderDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required int Quantity { get; init; }

    public required OrderStatus Status { get; init; }

    public string? Note { get; init; }
}
