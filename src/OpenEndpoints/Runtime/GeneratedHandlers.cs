// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;
using System.Numerics;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Enums;
using OpenEndpoints.Extensions;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Models;
using OpenTransport.Serialization;

namespace OpenEndpoints.Runtime;

/// <summary>Reads a JSON body with a generated codec (<c>Codec.Json.Read</c>).</summary>
/// <typeparam name="T">The request type.</typeparam>
public delegate WireReason JsonBodyReader<T>(ReadOnlySequence<byte> input, out T? value);

/// <summary>Reads the wire text of a scalar kind (<c>JsonNumbers.ParseInt32</c>, <c>WireTimes.ParseDate</c>).</summary>
/// <typeparam name="T">The value type.</typeparam>
public delegate WireReason WireTextReader<T>(ReadOnlySpan<byte> text, out T value);

/// <summary>Writes a JSON body with a generated codec (<c>Codec.Json.Write</c>).</summary>
/// <typeparam name="T">The response type.</typeparam>
public delegate WireReason JsonBodyWriter<in T>(T value, IBufferWriter<byte> output);

/// <summary>A request body read: the value when <see cref="IsRead"/>, else the problem is written.</summary>
/// <typeparam name="T">The request type.</typeparam>
[SuppressMessage(
    "Performance",
    "CA1815:Override equals and operator equals on value types",
    Justification = "A read result is consumed once by generated code and never compared."
)]
public readonly struct BodyRead<T>
{
    internal BodyRead(T value)
    {
        IsRead = true;
        Value = value;
    }

    /// <summary>Whether the body was read; when false the problem response is already written.</summary>
    public bool IsRead { get; }

    /// <summary>The request when <see cref="IsRead"/>.</summary>
    public T Value { get; }
}

/// <summary>
/// The steps of a generated endpoint handler: map with the endpoint's conventions, read the body
/// with a generated codec, validate, and write the result with a generated codec. No reflection,
/// no <c>System.Text.Json</c> serializer and no run-time code. For generated code only.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static partial class GeneratedHandlers
{
    private const string JSON = "application/json";

    private static readonly byte[] EmptyObject = "{}"u8.ToArray();

    /// <summary>
    /// Maps <paramref name="handler"/> at the endpoint's pattern and method with the endpoint's
    /// problems, security, name, description, tags, obsolescence and <c>Configure</c> hook, the
    /// same conventions as the dynamic path. Also maps the 405 route of the pattern, which
    /// <see cref="NotAllowedPolicy"/> drops whenever a real endpoint answers the request.
    /// </summary>
    public static RouteHandlerBuilder Map<TEndpoint>(
        IEndpointRouteBuilder builder,
        RequestDelegate handler
    )
        where TEndpoint : IEndpoint
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(handler);
        var mapped = new RouteHandlerBuilder([
            builder.MapMethods(
                TEndpoint.Pattern,
                [TEndpoint.Method.ToHttpMethod().Method],
                handler
            ),
        ]);
        if (TEndpoint.Method == EndpointMethods.FormPost)
        {
            mapped.DisableAntiforgery();
        }

        mapped.ApplyProblems<TEndpoint>();
        mapped.ApplySecurity<TEndpoint>();
        mapped.ApplyMetadata<TEndpoint>();
        TEndpoint.Configure(mapped);
        MapNotAllowedRoute(builder, TEndpoint.Pattern, [TEndpoint.Method.ToHttpMethod().Method]);
        return mapped;
    }

    /// <summary>
    /// Maps <paramref name="pattern"/>, the composed path of a hub operation that lists no
    /// <c>rest</c> (OT-CAT-061), for every method to the 405 <c>not-allowed</c> problem of OT-SES-800.
    /// The route allows anonymous callers, so the answer comes before any credential is judged
    /// (OT-SES-803), and it is left out of the host's own API description.
    /// </summary>
    public static IEndpointConventionBuilder MapNotAllowed(
        IEndpointRouteBuilder builder,
        string pattern
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        return MapNotAllowedRoute(builder, pattern, []);
    }

    private static IEndpointConventionBuilder MapNotAllowedRoute(
        IEndpointRouteBuilder builder,
        string pattern,
        IReadOnlyList<string> methods
    )
    {
        var route = builder
            .Map(pattern, NotAllowed)
            .WithMetadata(new OpenEndpointsRouteMetadata(), new NotAllowedRouteMetadata(methods))
            .AllowAnonymous()
            .ExcludeFromDescription();

        // A filter of an outer group guards the endpoints, and the 405 comes before any of its checks.
        route.Add(static endpoint => endpoint.FilterFactories.Clear());
        return route;
    }

    private static Task NotAllowed(HttpContext context) =>
        RestRouteMatcher.WriteNotAllowedAsync(context);

    /// <summary>
    /// Reads the whole request body and decodes it with <paramref name="read"/>. A body the codec
    /// refuses answers the <see cref="ValidationError"/> problem with the refusal reason under
    /// <c>body</c>; so does a read the reader reports as canceled (<c>ReadResult.IsCanceled</c>), whose
    /// bytes are a part of the body and are never decoded. The whole body is
    /// held in memory until it is decoded, up to the server's request body limit (Kestrel's
    /// default is about 30 MB); docs/aot-baseline.md says so.
    /// </summary>
    public static async ValueTask<BodyRead<T>> ReadJsonAsync<T>(
        HttpContext context,
        JsonBodyReader<T> read
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(read);
        var reader = context.Request.BodyReader;
        ReadResult result;
        while (true)
        {
            result = await reader.ReadAsync(context.RequestAborted);
            if (result.IsCanceled)
            {
                // The bytes of a canceled read are a part of the body, never decoded.
                reader.AdvanceTo(result.Buffer.End);
                await Refused(context, "body", "The request body could not be read.");
                return default;
            }

            if (result.IsCompleted)
            {
                break;
            }

            reader.AdvanceTo(result.Buffer.Start, result.Buffer.End);
        }

        WireReason reason;
        T? value;
        try
        {
            reason = read(result.Buffer, out value);
        }
        finally
        {
            reader.AdvanceTo(result.Buffer.End);
        }

        if (reason == WireReason.None && value is not null)
        {
            return new BodyRead<T>(value);
        }

        var message =
            reason == WireReason.None
                ? "The request body is null."
                : "The request body is not valid: " + reason.ToString() + ".";
        await Refused(context, "body", message);
        return default;
    }

    /// <summary>
    /// Runs the registered <see cref="IRequestValidator{TRequest}"/>, if any. A failure answers the
    /// <see cref="ValidationError"/> problem and returns false.
    /// </summary>
    public static async ValueTask<bool> ValidateAsync<TRequest>(
        HttpContext context,
        TRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        var validator = context.RequestServices.GetService<IRequestValidator<TRequest>>();
        if (await validator.Validate(request, context.RequestAborted) is { } problem)
        {
            await problem.ExecuteAsync(context);
            return false;
        }

        return true;
    }

    /// <summary>
    /// The one text of a route, query, header or form value: false when the value is repeated,
    /// <paramref name="text"/> null when it is absent.
    /// </summary>
    public static bool TryText(StringValues values, out string? text)
    {
        if (values.Count > 1)
        {
            text = null;
            return false;
        }

        text = values.Count == 1 ? values[0] : null;
        return true;
    }

    /// <summary>
    /// Parses the wire text of a scalar kind with the OpenTransport text reader of that kind
    /// (<c>JsonNumbers</c>, <c>WireTimes</c>): the one text the document describes and a JSON body
    /// carries, so no sign, space, separator or other spelling the reader refuses is accepted.
    /// </summary>
    public static bool TryWire<T>(string text, WireTextReader<T> read, out T value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(read);
        var count = Encoding.UTF8.GetByteCount(text);
        byte[]? rented = null;
        var bytes =
            count <= 128 ? stackalloc byte[128] : (rented = ArrayPool<byte>.Shared.Rent(count));
        try
        {
            var written = Encoding.UTF8.GetBytes(text, bytes);
            if (read(bytes[..written], out value) == WireReason.None)
            {
                return true;
            }

            value = default!;
            return false;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Parses the <c>decimal128</c> text of a <see cref="decimal"/> (spec P81): the datum must fit
    /// <see cref="decimal"/>'s 96-bit coefficient and scale, or the value is refused; nothing is
    /// rounded.
    /// </summary>
    public static bool TryDecimal(string text, out decimal value)
    {
        if (
            TryWire<Decimal128>(text, JsonNumbers.ParseDecimal128, out var datum)
            && OtDecimal.ToSystemDecimal(datum, out value) == WireReason.None
        )
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Parses <c>true</c> or <c>false</c>, exactly: the boolean kind's one text.</summary>
    public static bool TryBoolean(string text, out bool value)
    {
        value = string.Equals(text, "true", StringComparison.Ordinal);
        return value || string.Equals(text, "false", StringComparison.Ordinal);
    }

    /// <summary>
    /// Parses an integer enum (documented as <c>{type: integer, enum: [values]}</c>): the text must
    /// be one of the declared members' value texts, so a name, a sign, a leading zero or a value
    /// no member has is refused.
    /// </summary>
    public static bool TryEnumValue<TEnum>(
        string text,
        ReadOnlySpan<string> texts,
        ReadOnlySpan<TEnum> members,
        out TEnum value
    )
        where TEnum : struct, Enum
    {
        for (var i = 0; i < texts.Length; i++)
        {
            if (string.Equals(text, texts[i], StringComparison.Ordinal))
            {
                value = members[i];
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Parses a string enum (one with <c>JsonStringEnumConverter</c>, documented as
    /// <c>{type: string, enum: [names]}</c>) by its exact member name. Numbers, other casings and
    /// combinations that name no member are refused. An integer enum is
    /// <see cref="TryEnumValue{TEnum}"/>.
    /// </summary>
    public static bool TryEnum<TEnum>(string text, out TEnum value)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(text);
        if (
            text.Length > 0
            && (char.IsLetter(text[0]) || text[0] == '_')
            && Enum.TryParse(text, ignoreCase: false, out value)
            && Enum.IsDefined(value)
            && string.Equals(value.ToString(), text, StringComparison.Ordinal)
        )
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Parses a uuid from its one text, lowercase RFC 9562 (the <c>uuid</c> kind of the wire, which
    /// is also its form in paths and queries); braces, uppercase and every other spelling are refused.
    /// </summary>
    public static bool TryUuid(string text, out Guid value)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length != WireUuid.TextLength)
        {
            value = default;
            return false;
        }

        Span<byte> bytes = stackalloc byte[WireUuid.TextLength];
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] > 0x7F)
            {
                value = default;
                return false;
            }

            bytes[i] = (byte)text[i];
        }

        return WireUuid.Parse(bytes, out value) == WireReason.None;
    }

    /// <summary>
    /// Answers the <see cref="ValidationError"/> problem (422, declared on every operation) for a
    /// parameter that is missing, repeated or does not parse.
    /// </summary>
    public static Task BadParameterAsync(HttpContext context, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Refused(context, name, "The value is missing, repeated or not valid.");
    }

    private static Task Refused(HttpContext context, string field, string message) =>
        new ValidationError(
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] }
        )
            .MapError()
            .ExecuteAsync(context);

    /// <summary>
    /// Writes a handler result: an outcome as its problem, a value with <paramref name="write"/>
    /// and the endpoint's success status (200 for GET, 202 otherwise). The value is encoded into a
    /// buffer first, so a refused write answers 500 with nothing of the value sent.
    /// </summary>
    public static async Task WriteAsync<TEndpoint, TResponse>(
        HttpContext context,
        EndpointResult<TResponse> result,
        JsonBodyWriter<TResponse> write
    )
        where TEndpoint : IEndpoint
        where TResponse : notnull
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(write);
        switch (result.Value)
        {
            case Outcome outcome:
                await outcome.MapError().ExecuteAsync(context);
                return;
            case TResponse value:
                var buffer = new ArrayBufferWriter<byte>();
                var reason = write(value, buffer);
                if (reason != WireReason.None)
                {
                    Log.ResponseRefused(Logger(context), typeof(TEndpoint).Name, reason);
                    await new InternalServerError("The response could not be written.")
                        .MapError()
                        .ExecuteAsync(context);
                    return;
                }

                context.Response.StatusCode = SuccessStatus<TEndpoint>();
                context.Response.ContentType = JSON;
                context.Response.ContentLength = buffer.WrittenCount;
                await context.Response.BodyWriter.WriteAsync(
                    buffer.WrittenMemory,
                    context.RequestAborted
                );
                return;
            default:
                await InvalidResult(context);
                return;
        }
    }

    /// <summary>
    /// Writes the result of an endpoint with no response type: an outcome as its problem, success
    /// as the endpoint's success status and the empty object the document describes.
    /// </summary>
    public static async Task WriteAsync<TEndpoint>(
        HttpContext context,
        EndpointSuccessResult result
    )
        where TEndpoint : IEndpoint
    {
        ArgumentNullException.ThrowIfNull(context);
        switch (result.Value)
        {
            case Outcome outcome:
                await outcome.MapError().ExecuteAsync(context);
                return;
            case Abstractions.Enums.SuccessOutcome:
                context.Response.StatusCode = SuccessStatus<TEndpoint>();
                context.Response.ContentType = JSON;
                context.Response.ContentLength = 2;
                await context.Response.BodyWriter.WriteAsync(EmptyObject, context.RequestAborted);
                return;
            default:
                await InvalidResult(context);
                return;
        }
    }

    /// <summary>
    /// Writes a file result: an outcome as its problem, a file as its stream with its content type
    /// and name. The stream is disposed, and the temporary file deleted or the completion callback
    /// run, when the response completes.
    /// </summary>
    public static async Task WriteFileAsync<TEndpoint>(
        HttpContext context,
        EndpointResult<FileResponse> result
    )
        where TEndpoint : IEndpoint
    {
        ArgumentNullException.ThrowIfNull(context);
        switch (result.Value)
        {
            case Outcome outcome:
                await outcome.MapError().ExecuteAsync(context);
                return;
            case FileResponse file:
                var logger = Logger(context);
                var cancellationToken = context.RequestAborted;
                context.Response.OnCompleted(async () =>
                {
                    try
                    {
                        await file.Stream.DisposeAsync();
                        if (!string.IsNullOrEmpty(file.FileToDeleteOnClose))
                        {
                            File.Delete(file.FileToDeleteOnClose);
                        }
                        else if (file.OnComplete is not null)
                        {
                            await file.OnComplete(cancellationToken);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Log.TemporaryFileNotDeleted(logger, typeof(TEndpoint).Name, ex);
                    }
                });
                await Results
                    .File(
                        file.Stream,
                        file.ContentType ?? "application/octet-stream",
                        file.FileName
                    )
                    .ExecuteAsync(context);
                return;
            default:
                await InvalidResult(context);
                return;
        }
    }

    private static int SuccessStatus<TEndpoint>()
        where TEndpoint : IEndpoint =>
        TEndpoint.Method == EndpointMethods.Get
            ? StatusCodes.Status200OK
            : StatusCodes.Status202Accepted;

    private static Task InvalidResult(HttpContext context) =>
        new InternalServerError("Invalid endpoint result").MapError().ExecuteAsync(context);

    private static ILogger Logger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("OpenEndpoints");

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 10,
            Level = LogLevel.Error,
            Message = "The response of endpoint {Endpoint} was refused by its codec: {Reason}."
        )]
        public static partial void ResponseRefused(
            ILogger logger,
            string endpoint,
            WireReason reason
        );

        [LoggerMessage(
            EventId = 11,
            Level = LogLevel.Error,
            Message = "The temporary file of endpoint {Endpoint} could not be deleted."
        )]
        public static partial void TemporaryFileNotDeleted(
            ILogger logger,
            string endpoint,
            Exception exception
        );
    }
}
