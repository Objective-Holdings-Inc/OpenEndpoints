# Telemetry

Every endpoint invoke, through a generated handler or the dynamic path, runs inside a span of the
`ActivitySource` named `OpenEndpoints` and records one measurement on the histogram
`openendpoints.endpoint.duration` (seconds) of the `Meter` named `OpenEndpoints`. The library uses
the platform types only and takes no telemetry package; ASP.NET Core's own request span and
`http.server.request.duration` stay as they are, and the endpoint span is their child.

| Tag | Value |
| --- | --- |
| `openendpoints.endpoint` | the endpoint `Name` |
| `http.request.method` | the HTTP method |
| `http.response.status_code` | the status written |

A span and a measurement never carry a route value, a query, a header or a body, so no secret or
personal data reaches the telemetry pipeline. A status of 500 or more sets the span status to
error. The log messages of the library (`GlobalExceptionHandler`, the generated handlers) carry the
request id, the endpoint name and the codec refusal reason only.

A host collects them with OpenTelemetry:

```text
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource("OpenEndpoints").AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddMeter("OpenEndpoints").AddAspNetCoreInstrumentation());
```
