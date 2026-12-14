// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Enums;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class EndpointResultTests
{
    [Test]
    public async Task Success_constructs_success_arm(CancellationToken cancellationToken = default)
    {
        _ = cancellationToken;
        EndpointResult<int> result = 7;

        var value = result switch
        {
            int success => success,
            _ => -1,
        };

        await Assert.That(value).IsEqualTo(7);
    }

    [Test]
    public async Task Failure_constructs_error_arm(CancellationToken cancellationToken = default)
    {
        _ = cancellationToken;
        EndpointResult<int> result = new NotFound("missing");

        var message = result switch
        {
            Outcome outcome => outcome.Detail,
            _ => null,
        };

        await Assert.That(message).IsEqualTo("missing");
    }

    [Test]
    public async Task Named_outcomes_convert_to_endpoint_result(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointResult<string> fromConflict = new Conflict("id", "dup");
        EndpointResult<string> fromNotFound = new NotFound("n");
        EndpointResult<string> fromForbidden = new Forbidden("s");
        EndpointResult<string> fromValidation = new ValidationError("v");
        EndpointResult<string> fromBad = new BadRequest("b");
        EndpointResult<string> fromTimeout = new RequestTimeout("t");
        EndpointResult<string> fromUnauthorized = new Unauthorized("u");
        EndpointResult<string> fromUnprocessable = new UnprocessableEntity("e");
        EndpointResult<string> fromTooMany = new TooManyRequests("r");
        EndpointResult<string> fromInternal = new InternalServerError("i");

        await Assert.That(fromConflict.Value is Conflict).IsTrue();
        await Assert.That(fromNotFound.Value is NotFound).IsTrue();
        await Assert.That(fromForbidden.Value is Forbidden).IsTrue();
        await Assert.That(fromValidation.Value is ValidationError).IsTrue();
        await Assert.That(fromBad.Value is BadRequest).IsTrue();
        await Assert.That(fromTimeout.Value is RequestTimeout).IsTrue();
        await Assert.That(fromUnauthorized.Value is Unauthorized).IsTrue();
        await Assert.That(fromUnprocessable.Value is UnprocessableEntity).IsTrue();
        await Assert.That(fromTooMany.Value is TooManyRequests).IsTrue();
        await Assert.That(fromInternal.Value is InternalServerError).IsTrue();
    }

    [Test]
    public async Task EndpointSuccessResult_success_arm(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointSuccessResult result = SuccessOutcome.Success;
        await Assert.That(result.Value is SuccessOutcome).IsTrue();
    }

    [Test]
    public async Task EndpointSuccessResult_error_arm(CancellationToken cancellationToken = default)
    {
        _ = cancellationToken;
        EndpointSuccessResult result = new BadRequest("no");
        await Assert.That(result.Value is BadRequest).IsTrue();
    }
}
