using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using MinimalEndpoints.Handlers;
using TUnit.Assertions;
using TUnit.Core;
using FluentValidationException = FluentValidation.ValidationException;
using FluentValidationFailure = FluentValidation.Results.ValidationFailure;

namespace MinimalEndpoints.Tests;

// #1401: GlobalExceptionHandler sent exception.Message and the exception type name to the client in Production.
public sealed class GlobalExceptionHandlerLeakTests
{
    private const string STORE_KEY = "Documents/123-A";

    private static readonly Func<Exception>[] Throwers =
    [
        static () => new InvalidOperationException($"Document '{STORE_KEY}' is not valid."),
        static () => new ArgumentException($"Bad id {STORE_KEY}."),
        static () => new KeyNotFoundException($"No {STORE_KEY}."),
        static () => new UnauthorizedAccessException($"Denied {STORE_KEY}."),
        static () => new SecurityException($"Denied {STORE_KEY}."),
        static () => new TimeoutException($"Timed out on {STORE_KEY}."),
        static () => new NotSupportedException($"Cannot {STORE_KEY}."),
        static () => new System.Text.Json.JsonException($"Bad value for {STORE_KEY}."),
    ];

    [Test]
    [Arguments("Production")]
    [Arguments("Staging")]
    public async Task OutsideDevelopmentAndTesting_NoExceptionTextOrTypeReachesClient(
        string environmentName,
        CancellationToken cancellationToken
    )
    {
        foreach (var thrower in Throwers)
        {
            var exception = thrower();
            var (status, body) = await HandleAsync(environmentName, exception, cancellationToken);

            await Assert.That(status).IsGreaterThanOrEqualTo(400);
            await Assert.That(body).DoesNotContain(STORE_KEY);
            await Assert.That(body).DoesNotContain(exception.GetType().Name);
            await Assert.That(body).DoesNotContain("StackTrace");
            await Assert.That(body).DoesNotContain("   at ");
        }
    }

    // #2358: a write that lost to another write is a retryable 409 with fixed text, in every environment.
    [Test]
    [Arguments("Production")]
    [Arguments("Development")]
    public async Task AWriteThatLostARace_Answers409_WithNoStoreKeyOrChangeVector(
        string environmentName,
        CancellationToken cancellationToken
    )
    {
        var exception = new Raven.Client.Exceptions.ConcurrencyException(
            $"Document '{STORE_KEY}' has change vector A:1, but Put was attempted with change vector A:2"
        );

        var (status, body) = await HandleAsync(environmentName, exception, cancellationToken);

        await Assert.That(status).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(body).DoesNotContain(STORE_KEY);
        await Assert.That(body).DoesNotContain("change vector");
        await Assert.That(body).Contains("record-changed");
    }

    [Test]
    public async Task Production_AnswerCarriesRequestIdToFindTheLoggedException(
        CancellationToken cancellationToken
    )
    {
        var (status, body) = await HandleAsync(
            Environments.Production,
            new InvalidOperationException(STORE_KEY),
            cancellationToken
        );

        using var json = JsonDocument.Parse(body);
        await Assert.That(status).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(json.RootElement.GetProperty("requestId").GetString()).IsNotEmpty();
    }

    [Test]
    public async Task Production_ValidationMessagesWrittenByTheDeveloperStayVisible(
        CancellationToken cancellationToken
    )
    {
        var exception = new FluentValidationException([
            new FluentValidationFailure("Name", "Name is required."),
        ]);

        var (status, body) = await HandleAsync(
            Environments.Production,
            exception,
            cancellationToken
        );

        await Assert.That(status).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(body).Contains("Name is required.");
    }

    [Test]
    [Arguments("Development")]
    [Arguments("Testing")]
    public async Task DevelopmentAndTesting_KeepTheExceptionTextForDiagnosis(
        string environmentName,
        CancellationToken cancellationToken
    )
    {
        var (_, body) = await HandleAsync(
            environmentName,
            new InvalidOperationException($"Document '{STORE_KEY}' is not valid."),
            cancellationToken
        );

        await Assert.That(body).Contains(STORE_KEY);
        await Assert.That(body).Contains(nameof(InvalidOperationException));
    }

    private static async Task<(int Status, string Body)> HandleAsync(
        string environmentName,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var environment = Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { EnvironmentName = environmentName }
        ).Environment;
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();
        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance,
            environment,
            services.GetRequiredService<IProblemDetailsService>()
        );
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = "GET";
        context.Request.Path = "/x";
        context.Response.Body = body;

        var handled = await handler.TryHandleAsync(context, exception, cancellationToken);

        await Assert.That(handled).IsTrue();
        return (context.Response.StatusCode, System.Text.Encoding.UTF8.GetString(body.ToArray()));
    }
}
