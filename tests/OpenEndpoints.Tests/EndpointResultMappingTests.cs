using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Errors;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Interfaces;
using TUnit.Assertions;
using TUnit.Core;

namespace MinimalEndpoints.Tests;

public sealed class EndpointResultMappingTests
{
    [Test]
    public async Task ToProblemDetails_CarriesCodeMessageAndHttpStatus(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cases = new (MinimalError Error, int Status)[]
        {
            (new NotFoundError("gone"), StatusCodes.Status404NotFound),
            (
                new ConflictError("Field", "gone") { FieldName = "Field" },
                StatusCodes.Status409Conflict
            ),
            (new SecurityError("gone"), StatusCodes.Status403Forbidden),
            (new NotFoundOrSecurityError("gone"), StatusCodes.Status403Forbidden),
            (new TimeoutError("gone"), StatusCodes.Status408RequestTimeout),
        };
        foreach (var (error, status) in cases)
        {
            var problem = error.ToProblemDetails();
            await Assert.That(problem.Status).IsEqualTo(status);
            await Assert.That(problem.Title).IsEqualTo(error.GetType().Name);
            await Assert.That(problem.Type).IsEqualTo(error.GetType().Name);
            await Assert.That(problem.Detail).IsEqualTo("gone");
        }
    }

    [Test]
    public async Task ToProblemDetails_ValidationError_CarriesErrors(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var problem = new ValidationError(
            new Dictionary<string, string[]>(StringComparer.Ordinal) { ["id"] = ["required"] }
        ).ToProblemDetails();

        await Assert.That(problem.Status).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(problem.Title).IsEqualTo(nameof(ValidationError));
        await Assert.That(problem.Extensions).ContainsKey("errors");
    }

    [Test]
    public async Task Success_for_get_maps_to_ok(CancellationToken cancellationToken = default)
    {
        EndpointResult<int> result = 7;

        var response = await ExecuteAsync(
            result.ToHttpResult<GetEndpoint, int>(),
            cancellationToken
        );

        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(response.Body.GetInt32()).IsEqualTo(7);
    }

    [Test]
    public async Task Success_for_non_get_maps_to_accepted(
        CancellationToken cancellationToken = default
    )
    {
        EndpointResult<int> result = 7;

        var response = await ExecuteAsync(
            result.ToHttpResult<PostEndpoint, int>(),
            cancellationToken
        );

        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status202Accepted);
        await Assert.That(response.Body.GetInt32()).IsEqualTo(7);
    }

    [Test]
    public async Task Success_with_result_value_passes_through(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        EndpointResult<IResult> result = Results.NoContent();

        var response = await ExecuteStatusAsync(result.ToHttpResult<GetEndpoint, IResult>());

        await Assert.That(response).IsEqualTo(StatusCodes.Status204NoContent);
    }

    [Test]
    public async Task Common_errors_map_to_expected_problem_details(
        CancellationToken cancellationToken = default
    )
    {
        var cases = new (MinimalError Error, int StatusCode, string Type)[]
        {
            (new NotFoundError("missing"), StatusCodes.Status404NotFound, nameof(NotFoundError)),
            (
                new ConflictError("name", "duplicate") { FieldName = "name" },
                StatusCodes.Status409Conflict,
                nameof(ConflictError)
            ),
            (new SecurityError("denied"), StatusCodes.Status403Forbidden, nameof(SecurityError)),
            (
                new NotFoundOrSecurityError("denied"),
                StatusCodes.Status403Forbidden,
                nameof(NotFoundOrSecurityError)
            ),
            (
                new ValidationError(
                    new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["name"] = ["required"],
                    }
                ),
                StatusCodes.Status400BadRequest,
                ""
            ),
            (new TimeoutError("slow"), StatusCodes.Status408RequestTimeout, nameof(TimeoutError)),
            (new BadRequestError("bad"), StatusCodes.Status400BadRequest, nameof(BadRequestError)),
        };

        foreach (var testCase in cases)
        {
            EndpointResult<int> result = testCase.Error switch
            {
                NotFoundError error => error,
                ConflictError error => error,
                SecurityError error => error,
                NotFoundOrSecurityError error => error,
                ValidationError error => error,
                TimeoutError error => error,
                BadRequestError error => error,
                _ => throw new InvalidOperationException(),
            };
            var response = await ExecuteAsync(
                result.ToHttpResult<PostEndpoint, int>(),
                cancellationToken
            );

            await Assert.That(response.StatusCode).IsEqualTo(testCase.StatusCode);

            if (testCase.Type.Length > 0)
            {
                await Assert
                    .That(response.Body.GetProperty("type").GetString())
                    .IsEqualTo(testCase.Type);
            }
            else
            {
                await Assert
                    .That(response.Body.GetProperty("errors").GetProperty("name")[0].GetString())
                    .IsEqualTo("required");
            }
        }
    }

    [Test]
    public async Task CommonHttpErrors_generic_result_maps_errors(
        CancellationToken cancellationToken = default
    )
    {
        EndpointResult<int, CommonHttpErrors> result = new NotFoundError("gone");
        var response = await ExecuteAsync(
            result.ToHttpResult<GetEndpoint, int>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    [Test]
    public async Task CommonHttpErrors_generic_result_maps_success(
        CancellationToken cancellationToken = default
    )
    {
        EndpointResult<int, CommonHttpErrors> result = 42;
        var response = await ExecuteAsync(
            result.ToHttpResult<GetEndpoint, int>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(response.Body.GetInt32()).IsEqualTo(42);
    }

    [Test]
    public async Task EndpointErrorResult_maps_error(CancellationToken cancellationToken = default)
    {
        EndpointErrorResult result = new NotFoundError("x");
        var response = await ExecuteAsync(
            result.ToHttpErrorResult<GetEndpoint>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    [Test]
    public async Task EndpointSuccessResult_maps_success(
        CancellationToken cancellationToken = default
    )
    {
        EndpointSuccessResult result = SuccessOutcome.Success;
        var response = await ExecuteAsync(
            result.ToHttpErrorResult<PostEndpoint>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status202Accepted);
    }

    [Test]
    public async Task EndpointSuccessResult_maps_error(
        CancellationToken cancellationToken = default
    )
    {
        EndpointSuccessResult result = new SecurityError("nope");
        var response = await ExecuteAsync(
            result.ToHttpErrorResult<GetEndpoint>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    [Test]
    public async Task Default_result_maps_to_internal_server_error(
        CancellationToken cancellationToken = default
    )
    {
        EndpointResult<int> result = default;

        var response = await ExecuteAsync(
            result.ToHttpResult<PostEndpoint, int>(),
            cancellationToken
        );

        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert
            .That(response.Body.GetProperty("type").GetString())
            .IsEqualTo("InvalidEndpointResult");
    }

    [Test]
    public async Task Default_success_result_maps_to_invalid(
        CancellationToken cancellationToken = default
    )
    {
        EndpointSuccessResult result = default;
        var response = await ExecuteAsync(
            result.ToHttpErrorResult<GetEndpoint>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status500InternalServerError);
    }

    [Test]
    public async Task Default_common_errors_generic_maps_to_invalid(
        CancellationToken cancellationToken = default
    )
    {
        EndpointResult<int, CommonHttpErrors> result = default;
        var response = await ExecuteAsync(
            result.ToHttpResult<GetEndpoint, int>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status500InternalServerError);
    }

    [Test]
    public async Task MapException_maps_all_known_error_types(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert.That(new NotFoundError("a").MapException()).IsTypeOf<KeyNotFoundException>();
        await Assert
            .That(new ConflictError("f", "c") { FieldName = "f" }.MapException())
            .IsTypeOf<InvalidOperationException>();
        await Assert
            .That(new SecurityError("s").MapException())
            .IsTypeOf<UnauthorizedAccessException>();
        await Assert
            .That(new NotFoundOrSecurityError("n").MapException())
            .IsTypeOf<UnauthorizedAccessException>();
        await Assert.That(new ValidationError("v").MapException()).IsTypeOf<ArgumentException>();
        await Assert.That(new BadRequestError("b").MapException()).IsTypeOf<ArgumentException>();
        await Assert.That(new TimeoutError("t").MapException()).IsTypeOf<TimeoutException>();
    }

    [Test]
    public async Task MapException_rejects_unknown_minimal_error(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert
            .That(() => new UnknownMinimalError("x").MapException())
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task MapError_rejects_unknown_minimal_error(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert
            .That(() => new UnknownMinimalError("x").MapError())
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Null_title_messages_use_defaults(
        CancellationToken cancellationToken = default
    )
    {
        var cases = new MinimalError[]
        {
            new NotFoundError(null),
            new ConflictError("field", null!) { FieldName = "field" },
            new SecurityError(null),
            new NotFoundOrSecurityError(null),
            new BadRequestError(null),
            new TimeoutError(null),
        };

        foreach (var error in cases)
        {
            EndpointResult<int> result = error switch
            {
                NotFoundError e => e,
                ConflictError e => e,
                SecurityError e => e,
                NotFoundOrSecurityError e => e,
                BadRequestError e => e,
                TimeoutError e => e,
                _ => throw new InvalidOperationException(),
            };
            var response = await ExecuteAsync(
                result.ToHttpResult<GetEndpoint, int>(),
                cancellationToken
            );
            await Assert.That(response.StatusCode).IsGreaterThanOrEqualTo(400);
            await Assert.That(response.Body.TryGetProperty("title", out _)).IsTrue();
        }
    }

    private static async Task<ExecutedResponse> ExecuteAsync(
        IResult result,
        CancellationToken cancellationToken
    )
    {
        await using var stream = new MemoryStream();
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Response.Body = stream;

        await result.ExecuteAsync(context);
        stream.Position = 0;
        var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        return new ExecutedResponse(context.Response.StatusCode, document.RootElement.Clone());
    }

    private static async Task<int> ExecuteStatusAsync(IResult result)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        await result.ExecuteAsync(context);
        return context.Response.StatusCode;
    }

    private sealed record ExecutedResponse(int StatusCode, JsonElement Body);

    private sealed record UnknownMinimalError(string? Message) : MinimalError(Message);

    private sealed class GetEndpoint : IEndpoint
    {
        public static string Pattern => "/test";
        public static EndpointMethods Method => EndpointMethods.Get;
        public static string Name => nameof(GetEndpoint);
        public static string DisplayName => nameof(GetEndpoint);
        public static string Description => nameof(GetEndpoint);
        public static IReadOnlyCollection<System.Net.HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;
    }

    private sealed class PostEndpoint : IEndpoint
    {
        public static string Pattern => "/test";
        public static EndpointMethods Method => EndpointMethods.Post;
        public static string Name => nameof(PostEndpoint);
        public static string DisplayName => nameof(PostEndpoint);
        public static string Description => nameof(PostEndpoint);
        public static IReadOnlyCollection<System.Net.HttpStatusCode> Problems => [];
        public static IReadOnlyCollection<Enum>? Roles => null;
    }
}
