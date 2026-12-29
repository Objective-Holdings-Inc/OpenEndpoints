// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Abstractions;
using OpenEndpoints.AotSmoke;
using OpenEndpoints.Generated;

var builder = WebApplication.CreateSlimBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddOpenEndpoints(static options => options.DetailedErrors = false);
builder.Services.AddSingleton<IRequestValidator<CreateItemRequest>, CreateItemValidator>();

await using var app = builder.Build();
app.UseExceptionHandler();
app.MapOpenEndpoints();
app.MapOpenEndpointsDocument("/openapi.json");
await app.StartAsync();

var failures = await AotSmokeTests.PublishedBinaryServesEveryEndpointKind(
    new Uri(app.Urls.First()),
    CancellationToken.None
);
await app.StopAsync();
foreach (var failure in failures)
{
    Console.Error.WriteLine("FAIL " + failure);
}

Console.WriteLine($"aot-smoke: {failures.Count} failure(s)");
return failures.Count == 0 ? 0 : 1;
