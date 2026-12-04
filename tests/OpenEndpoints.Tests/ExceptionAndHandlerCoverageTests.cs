using System.ComponentModel.DataAnnotations;
using System.Security;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Minimal.Abstractions.Exceptions;
using MinimalEndpoints.Enums;
using MinimalEndpoints.Extensions;
using MinimalEndpoints.Handlers;
using TUnit.Assertions;
using TUnit.Core;
using DataAnnotationsValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;
using FluentValidationException = FluentValidation.ValidationException;
using FluentValidationFailure = FluentValidation.Results.ValidationFailure;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace MinimalEndpoints.Tests;

public sealed class ExceptionAndHandlerCoverageTests
{
    [Test]
    public async Task ProcessException_maps_security_and_not_found_and_conflict(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var env = new TestHostEnvironment { EnvironmentName = Environments.Development };

        var security = new UnauthorizedAccessException("no").ProcessException(env);
        await Assert.That(await StatusOf(security)).IsEqualTo(StatusCodes.Status403Forbidden);

        var notFound = new NotFoundException("missing").ProcessException(env);
        await Assert.That(await StatusOf(notFound)).IsEqualTo(StatusCodes.Status404NotFound);

        var conflict = new ConflictException("dup").ProcessException(env);
        await Assert.That(await StatusOf(conflict)).IsEqualTo(StatusCodes.Status409Conflict);
    }

    [Test]
    public async Task ProcessException_maps_validation_exceptions(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var env = new TestHostEnvironment { EnvironmentName = Environments.Production };

        var dataAnnotations = new ValidationException(
            new DataAnnotationsValidationResult("bad", ["Name"]),
            null,
            null
        ).ProcessException(env);
        await Assert
            .That(await StatusOf(dataAnnotations))
            .IsEqualTo(StatusCodes.Status400BadRequest);

        var fluent = new FluentValidationException([
            new FluentValidationFailure("Name", "required"),
        ]).ProcessException(env);
        await Assert.That(await StatusOf(fluent)).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task ProcessException_maps_aggregate_inner_cases(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var env = new TestHostEnvironment { EnvironmentName = Environments.Development };

        var aggSecurity = new AggregateException(
            new InvalidOperationException("x"),
            new SecurityException("sec")
        ).ProcessException(env);
        await Assert.That(await StatusOf(aggSecurity)).IsEqualTo(StatusCodes.Status403Forbidden);

        var aggNotFound = new AggregateException(new NotFoundException("n")).ProcessException(env);
        await Assert.That(await StatusOf(aggNotFound)).IsEqualTo(StatusCodes.Status404NotFound);

        var aggConflict = new AggregateException(new ConflictException("c")).ProcessException(env);
        await Assert.That(await StatusOf(aggConflict)).IsEqualTo(StatusCodes.Status409Conflict);

        var aggDataAnn = new AggregateException(
            new ValidationException(new DataAnnotationsValidationResult("v", ["A"]), null, null)
        ).ProcessException(env);
        await Assert.That(await StatusOf(aggDataAnn)).IsEqualTo(StatusCodes.Status400BadRequest);

        var aggFluent = new AggregateException(
            new FluentValidationException([new FluentValidationFailure("B", "req")])
        ).ProcessException(env);
        await Assert.That(await StatusOf(aggFluent)).IsEqualTo(StatusCodes.Status400BadRequest);

        var aggDefault = new AggregateException(new UnmappedException("z")).ProcessException(env);
        await Assert.That(await StatusOf(aggDefault)).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task ProcessException_default_is_bad_request(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var env = new TestHostEnvironment { EnvironmentName = Environments.Production };
        var result = new UnmappedException("boom").ProcessException(env);
        await Assert.That(await StatusOf(result)).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task ExceptionExtensions_description_varies_by_environment(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        var ex = new InvalidOperationException("msg");
        var prod = new TestHostEnvironment { EnvironmentName = Environments.Production };
        var dev = new TestHostEnvironment { EnvironmentName = Environments.Development };

        await Assert.That(ex.GetDescription(prod)).IsEqualTo("msg");
        await Assert.That(ex.GetDescription(dev)).Contains("Message:");
        await Assert.That(ex.GetFullDescription(multiLine: false)).Contains("msg");
        await Assert.That(ex.GetFullDescription(multiLine: true)).Contains("Stack Trace:");
    }

    [Test]
    public async Task GlobalExceptionHandler_handles_known_exception_types(
        CancellationToken cancellationToken = default
    )
    {
        var env = new TestHostEnvironment { EnvironmentName = Environments.Development };
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            env,
            new CapturingProblemDetailsService()
        );

        await AssertHandled(handler, new ValidationException("ve"), cancellationToken);
        await AssertHandled(
            handler,
            new FluentValidationException([new FluentValidationFailure("x", "y")]),
            cancellationToken
        );
        await AssertHandled(handler, new TimeoutException("t"), cancellationToken);
        await AssertHandled(handler, new UnauthorizedAccessException("u"), cancellationToken);
        await AssertHandled(handler, new SecurityException("s"), cancellationToken);
        await AssertHandled(handler, new InvalidOperationException("i"), cancellationToken);
        await AssertHandled(
            handler,
            new ArgumentException("a", nameof(cancellationToken)),
            cancellationToken
        );
        await AssertHandled(handler, new UnmappedException("e"), cancellationToken);
        await AssertHandled(
            handler,
            new System.Text.Json.JsonException(
                "JSON deserialization for type 'ResetPasswordDto' was missing required properties including: 'UserName'."
            ),
            cancellationToken
        );
    }

    [Test]
    public async Task GlobalExceptionHandler_JsonException_is_bad_request(
        CancellationToken cancellationToken = default
    )
    {
        var env = new TestHostEnvironment { EnvironmentName = Environments.Development };
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            env,
            new CapturingProblemDetailsService()
        );
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Request.Method = "POST";
        context.Request.Path = "/contacts/v1/ResetPassword";
        var handled = await handler.TryHandleAsync(
            context,
            new System.Text.Json.JsonException(
                "JSON deserialization for type 'ResetPasswordDto' was missing required properties including: 'UserName'."
            ),
            cancellationToken
        );
        await Assert.That(handled).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task GlobalExceptionHandler_BadHttpRequestException_keeps_its_400_not_a_500(
        CancellationToken cancellationToken = default
    )
    {
        var env = new TestHostEnvironment { EnvironmentName = Environments.Production };
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            env,
            new CapturingProblemDetailsService()
        );
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Request.Method = "POST";
        context.Request.Path = "/contacts/v1/CallLogs/upsert";
        // What ASP.NET throws when the body is JSON that is missing a required member (#2275).
        var exception = new BadHttpRequestException(
            "Failed to read parameter \"CallLogDto request\" from the request body as JSON.",
            StatusCodes.Status400BadRequest,
            new System.Text.Json.JsonException(
                "JSON deserialization for type 'CallLogDto' was missing required properties including: 'durationMicroseconds'."
            )
        );

        var handled = await handler.TryHandleAsync(context, exception, cancellationToken);

        await Assert.That(handled).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    [Test]
    public async Task GlobalExceptionHandler_returns_true_when_request_aborted(
        CancellationToken cancellationToken = default
    )
    {
        var env = new TestHostEnvironment();
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            env,
            new CapturingProblemDetailsService()
        );
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var context = new DefaultHttpContext { RequestAborted = cts.Token };
        var handled = await handler.TryHandleAsync(
            context,
            new UnmappedException("x"),
            cancellationToken
        );
        await Assert.That(handled).IsTrue();
    }

    [Test]
    public async Task GlobalExceptionHandler_returns_false_when_response_started(
        CancellationToken cancellationToken = default
    )
    {
        var env = new TestHostEnvironment();
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            env,
            new CapturingProblemDetailsService()
        );
        var context = new DefaultHttpContext();
        // DefaultHttpContext only flips HasStarted after the first write.
        context.Features.Set<IHttpResponseFeature>(new StartedHttpResponseFeature());
        await Assert.That(context.Response.HasStarted).IsTrue();
        var handled = await handler.TryHandleAsync(
            context,
            new UnmappedException("x"),
            cancellationToken
        );
        await Assert.That(handled).IsFalse();
    }

    [Test]
    public async Task EndpointMethods_to_http_and_request_location(
        CancellationToken cancellationToken = default
    )
    {
        _ = cancellationToken;
        await Assert.That(EndpointMethods.Get.ToHttpMethod()).IsEqualTo(HttpMethod.Get);
        await Assert.That(EndpointMethods.Post.ToHttpMethod()).IsEqualTo(HttpMethod.Post);
        await Assert.That(EndpointMethods.Put.ToHttpMethod()).IsEqualTo(HttpMethod.Put);
        await Assert.That(EndpointMethods.Delete.ToHttpMethod()).IsEqualTo(HttpMethod.Delete);
        await Assert.That(EndpointMethods.Patch.ToHttpMethod()).IsEqualTo(HttpMethod.Patch);
        await Assert.That(EndpointMethods.FormPost.ToHttpMethod()).IsEqualTo(HttpMethod.Post);

        await Assert
            .That(EndpointMethods.Get.ToRequestLocation())
            .IsEqualTo(RequestLocations.Parameters);
        await Assert
            .That(EndpointMethods.Post.ToRequestLocation())
            .IsEqualTo(RequestLocations.Body);
        await Assert
            .That(EndpointMethods.FormPost.ToRequestLocation())
            .IsEqualTo(RequestLocations.Form);
        await Assert
            .That(EndpointMethods.Delete.ToRequestLocation())
            .IsEqualTo(RequestLocations.Parameters);
        await Assert.That(EndpointMethods.Put.ToRequestLocation()).IsEqualTo(RequestLocations.Body);
        await Assert
            .That(EndpointMethods.Patch.ToRequestLocation())
            .IsEqualTo(RequestLocations.Body);

        await Assert
            .That(() => ((EndpointMethods)999).ToHttpMethod())
            .Throws<ArgumentOutOfRangeException>();
        await Assert
            .That(() => ((EndpointMethods)999).ToRequestLocation())
            .Throws<ArgumentOutOfRangeException>();
    }

    private static async Task AssertHandled(
        GlobalExceptionHandler handler,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        context.Request.Method = "GET";
        context.Request.Path = "/x";
        context.Features.Set<IHttpActivityFeature>(new DummyActivityFeature());
        var handled = await handler.TryHandleAsync(context, exception, cancellationToken);
        await Assert.That(handled).IsTrue();
        await Assert.That(context.Response.StatusCode).IsGreaterThanOrEqualTo(400);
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

    private sealed class StartedHttpResponseFeature : IHttpResponseFeature
    {
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted => true;
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public void OnStarting(Func<object, Task> callback, object state) { }

        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    private sealed class UnmappedException(string message) : Exception(message);

    private sealed class CapturingProblemDetailsService : IProblemDetailsService
    {
        public ValueTask WriteAsync(ProblemDetailsContext context) => ValueTask.CompletedTask;

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context)
        {
            context.HttpContext.Response.StatusCode =
                context.ProblemDetails.Status ?? StatusCodes.Status500InternalServerError;
            return ValueTask.FromResult(true);
        }
    }

    private sealed class DummyActivityFeature : IHttpActivityFeature
    {
        public System.Diagnostics.Activity Activity { get; set; } =
            new System.Diagnostics.Activity("test");
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(Tests);
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
