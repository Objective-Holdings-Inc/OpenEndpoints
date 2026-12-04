using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Errors;
using TUnit.Assertions;
using TUnit.Core;

namespace MinimalEndpoints.Tests;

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
        EndpointResult<int> result = new NotFoundError("missing");

        var message = result switch
        {
            NotFoundError notFound => notFound.Message,
            _ => null,
        };

        await Assert.That(message).IsEqualTo("missing");
    }

    [Test]
    public async Task CommonHttpErrors_implicit_conversion_to_endpoint_result(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        CommonHttpErrors common = new ValidationError("bad");
        EndpointResult<string> result = common;
        await Assert.That(result.Value is ValidationError).IsTrue();
    }

    [Test]
    public async Task CommonHttpErrors_implicit_conversion_to_generic_endpoint_result(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        CommonHttpErrors common = new ConflictError("id", "dup") { FieldName = "id" };
        EndpointResult<string, CommonHttpErrors> result = common;
        await Assert.That(result.Value is ConflictError).IsTrue();
    }

    [Test]
    public async Task CommonHttpErrors_implicit_conversion_to_success_result(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        CommonHttpErrors common = new TimeoutError("late");
        EndpointSuccessResult result = common;
        await Assert.That(result.Value is TimeoutError).IsTrue();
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
    public async Task EndpointErrorResult_error_arm(CancellationToken cancellationToken = default)
    {
        _ = cancellationToken;
        EndpointErrorResult result = new BadRequestError("no");
        await Assert.That(result.Value is BadRequestError).IsTrue();
    }

    [Test]
    public async Task CommonHttpErrors_maps_every_arm_into_endpoint_result(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointResult<string> fromConflict = (CommonHttpErrors)
            new ConflictError("f", "c") { FieldName = "f" };
        EndpointResult<string> fromNotFound = (CommonHttpErrors)new NotFoundError("n");
        EndpointResult<string> fromNfs = (CommonHttpErrors)new NotFoundOrSecurityError("x");
        EndpointResult<string> fromSecurity = (CommonHttpErrors)new SecurityError("s");
        EndpointResult<string> fromValidation = (CommonHttpErrors)new ValidationError("v");
        EndpointResult<string> fromBad = (CommonHttpErrors)new BadRequestError("b");
        EndpointResult<string> fromTimeout = (CommonHttpErrors)new TimeoutError("t");

        await Assert.That(fromConflict.Value is ConflictError).IsTrue();
        await Assert.That(fromNotFound.Value is NotFoundError).IsTrue();
        await Assert.That(fromNfs.Value is NotFoundOrSecurityError).IsTrue();
        await Assert.That(fromSecurity.Value is SecurityError).IsTrue();
        await Assert.That(fromValidation.Value is ValidationError).IsTrue();
        await Assert.That(fromBad.Value is BadRequestError).IsTrue();
        await Assert.That(fromTimeout.Value is TimeoutError).IsTrue();
    }

    [Test]
    public async Task CommonHttpErrors_maps_every_arm_into_dual_and_success_results(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointResult<string, CommonHttpErrors> dual = (CommonHttpErrors)new BadRequestError("b");
        EndpointSuccessResult success = (CommonHttpErrors)new NotFoundError("n");
        await Assert.That(dual.Value is BadRequestError).IsTrue();
        await Assert.That(success.Value is NotFoundError).IsTrue();

        dual = (CommonHttpErrors)new ConflictError("id", "dup") { FieldName = "id" };
        success = (CommonHttpErrors)new SecurityError("s");
        await Assert.That(dual.Value is ConflictError).IsTrue();
        await Assert.That(success.Value is SecurityError).IsTrue();

        dual = (CommonHttpErrors)new NotFoundOrSecurityError("x");
        success = (CommonHttpErrors)new ValidationError("v");
        await Assert.That(dual.Value is NotFoundOrSecurityError).IsTrue();
        await Assert.That(success.Value is ValidationError).IsTrue();

        dual = (CommonHttpErrors)new TimeoutError("t");
        success = (CommonHttpErrors)new BadRequestError("b");
        await Assert.That(dual.Value is TimeoutError).IsTrue();
        await Assert.That(success.Value is BadRequestError).IsTrue();
    }
}
