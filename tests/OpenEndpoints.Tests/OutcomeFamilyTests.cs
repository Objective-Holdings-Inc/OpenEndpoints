// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Extensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class OutcomeFamilyTests
{
    [Test]
    public async Task EveryOutcomeMapsItsStatusToAProblem()
    {
        Outcome[] outcomes =
        [
            new BadRequest("bad"),
            new Unauthorized("unauth"),
            new Forbidden("no"),
            new NotFound("missing"),
            new Conflict("id", "dup"),
            new UnprocessableEntity("form"),
            new ValidationError(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["name"] = ["required"],
                },
                "invalid"
            ),
            new RequestTimeout("slow"),
            new TooManyRequests("wait"),
            new InternalServerError("boom"),
        ];

        foreach (var outcome in outcomes)
        {
            var problem = outcome.ToProblemDetails();
            await Assert.That(problem.Status).IsEqualTo(outcome.Status);
            await Assert.That(problem.Type).IsEqualTo(outcome.GetType().Name);
            await Assert.That(problem.Title).IsEqualTo(outcome.GetType().Name);

            var status = await StatusOf(outcome.MapError());
            await Assert.That(status).IsEqualTo(outcome.Status);
        }
    }

    private static async Task<int> StatusOf(IResult result)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        await result.ExecuteAsync(context);
        return context.Response.StatusCode;
    }
}
