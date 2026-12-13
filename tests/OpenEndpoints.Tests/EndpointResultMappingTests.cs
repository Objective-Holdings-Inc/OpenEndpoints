// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenEndpoints;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Enums;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class EndpointResultMappingTests
{
    [Test]
    public async Task ToProblemDetails_CarriesCodeMessageAndHttpStatus(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cases = new (Outcome Error, int Status)[]
        {
            (new NotFound("gone"), StatusCodes.Status404NotFound),
            (new Conflict(detail: "gone"), StatusCodes.Status409Conflict),
            (new Forbidden("gone"), StatusCodes.Status403Forbidden),
            (new Unauthorized("gone"), StatusCodes.Status401Unauthorized),
            (new RequestTimeout("gone"), StatusCodes.Status408RequestTimeout),
            (new TooManyRequests("gone"), StatusCodes.Status429TooManyRequests),
            (new InternalServerError("gone"), StatusCodes.Status500InternalServerError),
            (new UnprocessableEntity("gone"), StatusCodes.Status422UnprocessableEntity),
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
    public async Task ToProblemDetails_Conflict_CarriesFieldNameAsDetail(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var withDetail = new Conflict("email", "duplicate").ToProblemDetails();
        await Assert.That(withDetail.Status).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(withDetail.Title).IsEqualTo(nameof(Conflict));
        await Assert.That(withDetail.Type).IsEqualTo(nameof(Conflict));
        await Assert.That(withDetail.Detail).IsEqualTo("email");

        var fieldOnly = new Conflict("email").ToProblemDetails();
        await Assert.That(fieldOnly.Detail).IsEqualTo("email");
        var detailOnly = new Conflict(detail: "duplicate").ToProblemDetails();
        await Assert.That(detailOnly.Detail).IsEqualTo("duplicate");

        EndpointResult<int> result = new Conflict("email", "duplicate");
        var response = await ExecuteAsync(
            result.ToHttpResult<PostEndpoint, int>(),
            cancellationToken
        );
        await Assert.That(response.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(response.Body.GetProperty("detail").GetString()).IsEqualTo("email");
        await Assert
            .That(response.Body.GetProperty("title").GetString())
            .IsEqualTo(nameof(Conflict));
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

        await Assert.That(problem.Status).IsEqualTo(StatusCodes.Status422UnprocessableEntity);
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
        var cases = new (Outcome Error, int StatusCode, string Type)[]
        {
            (new NotFound("missing"), StatusCodes.Status404NotFound, nameof(NotFound)),
            (new Conflict("name", "duplicate"), StatusCodes.Status409Conflict, nameof(Conflict)),
            (new Forbidden("denied"), StatusCodes.Status403Forbidden, nameof(Forbidden)),
            (
                new ValidationError(
                    new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["name"] = ["required"],
                    }
                ),
                StatusCodes.Status422UnprocessableEntity,
                ""
            ),
            (
                new RequestTimeout("slow"),
                StatusCodes.Status408RequestTimeout,
                nameof(RequestTimeout)
            ),
            (new BadRequest("bad"), StatusCodes.Status400BadRequest, nameof(BadRequest)),
        };

        foreach (var testCase in cases)
        {
            EndpointResult<int> result = testCase.Error;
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
        EndpointSuccessResult result = new Forbidden("nope");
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
    public async Task MapException_maps_all_known_error_types(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert.That(new NotFound("a").MapException()).IsTypeOf<KeyNotFoundException>();
        await Assert
            .That(new Conflict("f", "c").MapException())
            .IsTypeOf<InvalidOperationException>();
        await Assert
            .That(new Forbidden("s").MapException())
            .IsTypeOf<UnauthorizedAccessException>();
        await Assert
            .That(new Unauthorized("u").MapException())
            .IsTypeOf<UnauthorizedAccessException>();
        await Assert.That(new ValidationError("v").MapException()).IsTypeOf<ArgumentException>();
        await Assert.That(new BadRequest("b").MapException()).IsTypeOf<ArgumentException>();
        await Assert
            .That(new UnprocessableEntity("e").MapException())
            .IsTypeOf<ArgumentException>();
        await Assert.That(new RequestTimeout("t").MapException()).IsTypeOf<TimeoutException>();
        await Assert.That(new TooManyRequests("r").MapException()).IsTypeOf<TimeoutException>();
        await Assert
            .That(new InternalServerError("i").MapException())
            .IsTypeOf<InvalidOperationException>();
    }

    [Test]
    public async Task MapError_unknown_outcome_uses_its_status(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var result = new FutureOutcome().MapError();
        var status = await ExecuteStatusAsync(result);
        await Assert.That(status).IsEqualTo(418);
    }

    [Test]
    public async Task Null_title_messages_use_defaults(
        CancellationToken cancellationToken = default
    )
    {
        var cases = new Outcome[]
        {
            new NotFound(null),
            new Conflict("field", null),
            new Forbidden(null),
            new BadRequest(null),
            new RequestTimeout(null),
        };

        foreach (var error in cases)
        {
            EndpointResult<int> result = error;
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

    private sealed record FutureOutcome : Outcome
    {
        public override int Status => 418;
    }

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
