// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace OpenEndpoints.Runtime;

/// <summary>
/// Traces and metrics around every endpoint invoke, through the platform's
/// <see cref="ActivitySource"/> and <see cref="Meter"/> named <see cref="NAME"/>: the library takes no
/// telemetry package; a host collects them with OpenTelemetry (<c>AddSource("OpenEndpoints")</c>,
/// <c>AddMeter("OpenEndpoints")</c>, see docs/telemetry.md). A span and a measurement carry the
/// endpoint name, the method and the status code, never a route value, query, header or body.
/// </summary>
public static class EndpointTelemetry
{
    /// <summary>The name of the activity source and of the meter.</summary>
    public const string NAME = "OpenEndpoints";

    /// <summary>The histogram of endpoint invoke durations, in seconds.</summary>
    public const string DURATION = "openendpoints.endpoint.duration";

    private static readonly ActivitySource Source = new(NAME);
    private static readonly Meter Meter = new(NAME);
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(
        DURATION,
        unit: "s",
        description: "The duration of an endpoint invoke, from routing to the written response."
    );

    /// <summary>Wraps the endpoint's request delegate, whichever path built it.</summary>
    internal static void Apply(IEndpointConventionBuilder builder, string name, string method) =>
        builder.Finally(endpoint =>
        {
            var inner = endpoint.RequestDelegate;
            if (inner is not null)
            {
                endpoint.RequestDelegate = context => InvokeAsync(context, inner, name, method);
            }
        });

    private static async Task InvokeAsync(
        HttpContext context,
        RequestDelegate inner,
        string name,
        string method
    )
    {
        var start = Stopwatch.GetTimestamp();
        using var activity = Source.StartActivity(name, ActivityKind.Internal);
        activity?.SetTag("openendpoints.endpoint", name);
        activity?.SetTag("http.request.method", method);
        string? errorType = null;
        try
        {
            await inner(context);
        }
        catch (Exception exception)
        {
            // The exception handler has not answered yet, so no status is final: the span and the
            // measurement say that the invoke failed and name the type, never the message.
            errorType = exception.GetType().FullName;
            throw;
        }
        finally
        {
            var status = context.Response.StatusCode;
            if (errorType is null)
            {
                activity?.SetTag("http.response.status_code", status);
                if (status >= StatusCodes.Status500InternalServerError)
                {
                    activity?.SetStatus(ActivityStatusCode.Error);
                }
            }
            else
            {
                activity?.SetTag("error.type", errorType);
                activity?.SetStatus(ActivityStatusCode.Error);
            }

            if (Duration.Enabled)
            {
                Duration.Record(
                    Stopwatch.GetElapsedTime(start).TotalSeconds,
                    new KeyValuePair<string, object?>("openendpoints.endpoint", name),
                    new KeyValuePair<string, object?>("http.request.method", method),
                    errorType is null
                        ? new KeyValuePair<string, object?>("http.response.status_code", status)
                        : new KeyValuePair<string, object?>("error.type", errorType)
                );
            }
        }
    }
}
