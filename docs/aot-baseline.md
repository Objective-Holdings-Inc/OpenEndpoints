# Native AOT baseline

Measured against the runtime, abstractions, adapter, merge, generator and extract
projects with `IsAotCompatible` on for Abstractions, the runtime and Merge, and off for
FluentValidation, AI, Generator and Build. Trim/AOT/single-file analyzers follow the
same split. New IL2026, IL3050 or IL2104 warnings outside this inventory fail the build
(`TreatWarningsAsErrors`).

The publish smoke (`tests/OpenEndpoints.AotSmoke`) in this slice reads the embedded document
string under Native AOT (`dotnet publish -p:PublishAot=true`). The extract CLI is an Exe, so
the smoke project builds it with a nested MSBuild (PublishAot and SelfContained removed)
instead of a `ProjectReference`; that reference is NETSDK1150 on a self-contained host.
Serving every endpoint kind is a later slice (D8).

## Package status (measured in slices S4 and S7)

| Package | Native AOT | Evidence |
| --- | --- | --- |
| `OpenEndpoints.Abstractions` | compatible | `IsAotCompatible`, no remaining IL2026/IL3050/IL2104 |
| `OpenEndpoints` | compatible with annotated remainder | remaining sites A1, A4, A5, A6 |
| `OpenEndpoints.FluentValidation` | **not compatible** | FluentValidation uses expression trees and reflection (A7). `IsAotCompatible` is false. Implement `IRequestValidator<T>` directly for AOT hosts |
| `OpenEndpoints.AI` | **not compatible until generated factories** | `AIFunctionFactory.Create` reflects over the delegate (A8). Public surface is annotated `RequiresUnreferencedCode` / `RequiresDynamicCode` |
| `OpenEndpoints.Merge` | compatible | rewrite on `System.Text.Json.Nodes`; A12–A14 removed |
| `OpenEndpoints.Generator` | **not compatible** | compiler component (netstandard2.0). Exempt from host AOT; `IsAotCompatible` is false |
| `OpenEndpoints.Build` | **not compatible** | extract CLI, not a runtime package. `IsAotCompatible` is false |

Build-time and optional packages (not in the runtime table above):

| Package | Native AOT | Evidence |
| --- | --- | --- |
| `OpenEndpoints.Merge.Tool` | compatible | console wrapper, `IsAotCompatible` |
| `OpenEndpoints.Merge.Build` | **not compatible** | MSBuild task loaded by the build engine; D8 generator-style exemption |
| `OpenEndpoints.Merge.Yarp` | compatible | JSON renderer, no YARP package reference |

## Recorded paths

| Id | Where | Why it remains | Replacement |
| --- | --- | --- | --- |
| A1 | `OpenEndpointsServiceCollectionExtensions.ConfigureEndpoints` | `Assembly.GetTypes` scan | generated `AddOpenEndpoints()` |
| A2 | `OpenEndpointsAiServiceCollectionExtensions.AddOpenEndpointsAi` | `GetInterfaces` / `MakeGenericMethod` | generated closed `ToAIFunction` |
| A3 | `CompileToAIFunctionFactory` | `Expression.Compile` | generated lambda |
| A4 | `*Endpoint.MapMethod` | generic `MapMethods` falls back to `RequestDelegateFactory` | generated request delegates |
| A5 | `EndpointResultMappingExtensions` | `Results.Ok` / `Results.Problem` serialize `object` | generated codecs |
| A6 | `GlobalExceptionHandler` | `ProblemDetails.Extensions` of `object?` | typed extensions + generated codecs |
| A7 | `OpenEndpoints.FluentValidation` | FluentValidation | consumer `IRequestValidator<T>` |
| A8 | `OpenEndpoints.AI.AIExtensions.ToAIFunction` | `AIFunctionFactory.Create` | generated closed factories |
| A9 | removed in S2 | `AddOpenApiOperationTransformer` | document is a build product |
| A12–A14 | removed in S7 | configuration binder, `object` JSON, YamlDotNet | `OpenEndpoints.Merge` rewrite |

Each remaining site is annotated with `RequiresUnreferencedCode` /
`RequiresDynamicCode` or `UnconditionalSuppressMessage` pointing here.
