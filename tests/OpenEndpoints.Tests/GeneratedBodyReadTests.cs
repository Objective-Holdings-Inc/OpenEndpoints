// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.IO.Pipelines;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using OpenEndpoints.Runtime;
using OpenTransport.Serialization;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>The body read of the generated handlers (#19 item 6).</summary>
public sealed class GeneratedBodyReadTests
{
    [Test]
    public async Task A_body_read_that_was_canceled_is_refused_and_never_decoded(
        CancellationToken cancellationToken = default
    )
    {
        // The reader reports a canceled read with the bytes that had arrived: a partial body.
        var pipe = new Pipe();
        await pipe.Writer.WriteAsync("{\"name\":\"par"u8.ToArray(), cancellationToken);
        pipe.Reader.CancelPendingRead();
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddLogging()
                .AddProblemDetails()
                .BuildServiceProvider(),
        };
        context.Features.Set<IRequestBodyPipeFeature>(new PipeFeature(pipe.Reader));
        using var response = new MemoryStream();
        context.Response.Body = response;
        var decoded = false;

        var result = await GeneratedHandlers.ReadJsonAsync<string>(
            context,
            (ReadOnlySequence<byte> input, out string? value) =>
            {
                decoded = true;
                value = Encoding.UTF8.GetString(input);
                return WireReason.None;
            }
        );

        await Assert.That(decoded).IsFalse();
        await Assert.That(result.IsRead).IsFalse();
        await Assert
            .That(context.Response.StatusCode)
            .IsEqualTo(StatusCodes.Status422UnprocessableEntity);
        using var problem = System.Text.Json.JsonDocument.Parse(response.ToArray());
        await Assert
            .That(problem.RootElement.GetProperty("errors").TryGetProperty("body", out _))
            .IsTrue();
    }

    private sealed class PipeFeature(PipeReader reader) : IRequestBodyPipeFeature
    {
        public PipeReader Reader => reader;
    }
}
