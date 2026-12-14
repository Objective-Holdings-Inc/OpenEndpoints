// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Sample.Orders.Endpoints;
using Sample.Orders.Groups;

[assembly: OpenEndpoints.OpenEndpointsRoot(typeof(OrdersGroup))]

var builder = WebApplication.CreateSlimBuilder(args);
builder.Services.AddTransient<ListOrdersEndpoint>();
builder.Services.AddTransient<GetOrderEndpoint>();
builder.Services.AddTransient<CreateOrderEndpoint>();
builder.Services.AddTransient<ListItemsEndpoint>();
builder.Services.AddTransient<HealthEndpoint>();
var app = builder.Build();
OrdersGroup.Register(app);
SystemGroup.Register(app);
app.Run();
