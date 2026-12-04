# Native AOT baseline (slice S2)

Measured against the extracted runtime and merge-prototype projects with
`IsAotCompatible` on and trim/AOT/single-file analyzers enabled. New IL2026,
IL3050 or IL2104 warnings outside this inventory fail the build
(`TreatWarningsAsErrors`).

The publish smoke (`tests/OpenEndpoints.AotSmoke`) is a later slice. This file
is the inventory that slice replaces.

## Recorded paths

| Id | Where | Why it remains | Replacement |
| --- | --- | --- | --- |
| A1 | `OpenEndpointsServiceCollectionExtensions.ConfigureEndpoints` | `Assembly.GetTypes` scan | generated `AddOpenEndpoints()` |
| A2 | same, AI factory | `GetInterfaces` / `MakeGenericMethod` | generated closed `ToAIFunction` |
| A3 | `CompileToAIFunctionFactory` | `Expression.Compile` | generated lambda |
| A4 | `*Endpoint.MapMethod` | generic `MapMethods` falls back to `RequestDelegateFactory` | generated request delegates |
| A5 | `EndpointResultMappingExtensions` | `Results.Ok` / `Results.Problem` serialize `object` | generated codecs |
| A6 | `GlobalExceptionHandler` | `ProblemDetails.Extensions` of `object?` | typed extensions + generated codecs |
| A7 | `RequestEndpoint` and siblings | FluentValidation | `IRequestValidator<T>` plus adapter package |
| A8 | `AIExtensions.ToAIFunction` | `AIFunctionFactory.Create` | `OpenEndpoints.AI` |
| A9 | removed in this slice | `AddOpenApiOperationTransformer` | document is a build product |
| A12–A14 | `OpenEndpoints.Merge` | configuration binder, `object` JSON, YamlDotNet | merge rewrite |

Each remaining site is annotated with `RequiresUnreferencedCode` /
`RequiresDynamicCode` or `UnconditionalSuppressMessage` pointing here.
