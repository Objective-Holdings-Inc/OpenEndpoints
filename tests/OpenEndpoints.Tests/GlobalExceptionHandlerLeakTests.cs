// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenEndpoints;
using OpenEndpoints.Handlers;
using TUnit.Assertions;
using TUnit.Core;
using DataAnnotationsValidationResult = System.ComponentModel.DataAnnotations.ValidationResult;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace OpenEndpoints.Tests;

public sealed class GlobalExceptionHandlerLeakTests
{
    private const string SENSITIVE_TOKEN = "record-123-A";

    private static readonly Func<Exception>[] Throwers =
    [
        static () => new InvalidOperationException($"Document '{SENSITIVE_TOKEN}' is not valid."),
        static () => new ArgumentException($"Bad id {SENSITIVE_TOKEN}."),
        static () => new KeyNotFoundException($"No {SENSITIVE_TOKEN}."),
        static () => new UnauthorizedAccessException($"Denied {SENSITIVE_TOKEN}."),
        static () => new SecurityException($"Denied {SENSITIVE_TOKEN}."),
        static () => new TimeoutException($"Timed out on {SENSITIVE_TOKEN}."),
        static () => new NotSupportedException($"Cannot {SENSITIVE_TOKEN}."),
        static () => new JsonException($"Bad value for {SENSITIVE_TOKEN}."),
    ];

    [Test]
    public async Task DetailedErrorsOff_NoExceptionTextOrTypeReachesClient(
        CancellationToken cancellationToken
    )
    {
        foreach (var thrower in Throwers)
        {
            var exception = thrower();
            var (status, body) = await HandleAsync(detailed: false, exception, cancellationToken);

            await Assert.That(status).IsGreaterThanOrEqualTo(400);
            await Assert.That(body).DoesNotContain(SENSITIVE_TOKEN);
            await Assert.That(body).DoesNotContain(exception.GetType().Name);
            await Assert.That(body).DoesNotContain("StackTrace");
            await Assert.That(body).DoesNotContain("   at ");
        }
    }

    [Test]
    public async Task AWriteThatLostARace_Answers409_WithNoStoreKeyOrChangeVector(
        CancellationToken cancellationToken
    )
    {
        var exception = new StoreConcurrencyException(
            $"Document '{SENSITIVE_TOKEN}' has change vector A:1, but Put was attempted with change vector A:2"
        );

        foreach (var detailed in new[] { false, true })
        {
            var (status, body) = await HandleAsync(
                detailed,
                exception,
                cancellationToken,
                static e => e is StoreConcurrencyException
            );

            await Assert.That(status).IsEqualTo(StatusCodes.Status409Conflict);
            await Assert.That(body).DoesNotContain(SENSITIVE_TOKEN);
            await Assert.That(body).DoesNotContain("change vector");
            await Assert.That(body).Contains("record-changed");
        }
    }

    [Test]
    public async Task AStoreConflictTheHostDidNotRegister_IsNotA409AndLeaksNothing(
        CancellationToken cancellationToken
    )
    {
        var exception = new StoreConcurrencyException($"Document '{SENSITIVE_TOKEN}' changed.");

        var (status, body) = await HandleAsync(detailed: false, exception, cancellationToken);

        await Assert.That(status).IsEqualTo(StatusCodes.Status500InternalServerError);
        await Assert.That(body).DoesNotContain(SENSITIVE_TOKEN);
    }

    [Test]
    public async Task DetailedErrorsOff_AnswerCarriesRequestIdToFindTheLoggedException(
        CancellationToken cancellationToken
    )
    {
        var (status, body) = await HandleAsync(
            detailed: false,
            new InvalidOperationException(SENSITIVE_TOKEN),
            cancellationToken
        );

        using var json = JsonDocument.Parse(body);
        await Assert.That(status).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(json.RootElement.GetProperty("requestId").GetString()).IsNotEmpty();
    }

    [Test]
    public async Task ValidationMessagesWrittenByTheDeveloperStayVisible(
        CancellationToken cancellationToken
    )
    {
        var exception = new ValidationException(
            new DataAnnotationsValidationResult("Name is required.", ["Name"]),
            null,
            null
        );

        var (status, body) = await HandleAsync(detailed: false, exception, cancellationToken);

        await Assert.That(status).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(body).Contains("Name is required.");
    }

    [Test]
    public async Task DetailedErrorsOn_KeepTheExceptionTextForDiagnosis(
        CancellationToken cancellationToken
    )
    {
        var (_, body) = await HandleAsync(
            detailed: true,
            new InvalidOperationException($"Document '{SENSITIVE_TOKEN}' is not valid."),
            cancellationToken
        );

        await Assert.That(body).Contains(SENSITIVE_TOKEN);
        await Assert.That(body).Contains(nameof(InvalidOperationException));
    }

    private static async Task<(int Status, string Body)> HandleAsync(
        bool detailed,
        Exception exception,
        CancellationToken cancellationToken,
        Func<Exception, bool>? isWriteConflict = null
    )
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();
        var handler = new GlobalExceptionHandler(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<GlobalExceptionHandler>.Instance,
            Options.Create(
                new OpenEndpointsOptions
                {
                    DetailedErrors = detailed,
                    IsWriteConflict = isWriteConflict,
                }
            ),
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

/// <summary>Stands in for a data store's optimistic-concurrency exception.</summary>
file sealed class StoreConcurrencyException(string message) : Exception(message);
