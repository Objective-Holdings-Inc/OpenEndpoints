// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Generator;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Generator.Tests;

public sealed class RoutePatternsTests
{
    [Test]
    public async Task Combine_joins_group_and_endpoint()
    {
        await Assert.That(RoutePatterns.Combine("/orders", "")).IsEqualTo("/orders");
        await Assert
            .That(RoutePatterns.Combine("/orders", "/{Id:guid}"))
            .IsEqualTo("/orders/{Id:guid}");
        await Assert.That(RoutePatterns.Combine("/", "/health")).IsEqualTo("/health");
    }

    [Test]
    public async Task OpenApiPath_strips_constraints()
    {
        var parameters = new List<RouteParameter>();
        var path = RoutePatterns.OpenApiPath("/orders/{Id:guid}/items/{n:int}", parameters);
        await Assert.That(path).IsEqualTo("/orders/{Id}/items/{n}");
        await Assert.That(parameters.Count).IsEqualTo(2);
        await Assert.That(parameters[0].Name).IsEqualTo("Id");
        await Assert.That(parameters[0].Constraint).IsEqualTo("guid");
        await Assert.That(parameters[1].Constraint).IsEqualTo("int");
    }
}
