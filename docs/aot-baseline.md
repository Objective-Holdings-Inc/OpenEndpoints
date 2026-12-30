# Native AOT baseline

Measured against the runtime, abstractions, adapter, merge, generator and extract
projects with `IsAotCompatible` on for Abstractions, the runtime and Merge, and off for
FluentValidation, AI, Generator and Build. Trim/AOT/single-file analyzers follow the
same split. New IL2026, IL3050 or IL2104 warnings outside this inventory fail the build
(`TreatWarningsAsErrors`).

The publish smoke (`tests/OpenEndpoints.AotSmoke`) is a host with every endpoint kind (response,
request-response with a JSON body, parameters from route, query and header, request without a
response, file, request file, form, validation failure, outcome problems, a thrown exception) and
the embedded document, published with `-p:PublishAot=true` and run as an executable: it calls each
endpoint over loopback, checks status and body, checks every body against the generated document,
and exits non-zero on any difference (D8 guard `AotSmokeTests.PublishedBinaryServesEveryEndpointKind`).
The same program runs under the JIT with `dotnet run --project tests/OpenEndpoints.AotSmoke`.
The extract CLI is an Exe, so the smoke project builds it with a nested MSBuild (PublishAot and
SelfContained removed) instead of a `ProjectReference`; that reference is NETSDK1150 on a
self-contained host.

A host that sets `OpenEndpointsRuntime=true` registers and serves its endpoints through generated
code (`AddOpenEndpoints()`, `MapOpenEndpoints()`, one request delegate per endpoint and the
generated codecs), so A1 and A4 do not run there and response bodies do not go through A5;
problem bodies (A5, A6) still go through ASP.NET's problem writer with the problem-details JSON
context that `AddProblemDetails` registers. The dynamic path (A4, A5) stays for hosts
without generated handlers: `Register` reaches it only while `RuntimeFeature.IsDynamicCodeSupported`
and the feature switch `OpenEndpoints.DynamicRegistration.IsSupported` are true; the package's
`build/OpenEndpoints.targets` sets the switch to false for trimmed and AOT publishes, so the trimmer
removes the branch. The one `UnconditionalSuppressMessage` for IL2026 on each `Register` names that
switch in its justification.

A generated handler reads the whole request body into memory and decodes it once, so a body costs
its full size in memory per request until the codec has run; the bound is the server's request body
limit (Kestrel's default is about 30 MB), which a host that takes large bodies lowers or raises per
endpoint. A read that the reader reports as canceled (`ReadResult.IsCanceled`) answers the 422
`ValidationError` problem under `body` and is never decoded.

## Package status (measured in slices S4 and S7)

| Package | Native AOT | Evidence |
| --- | --- | --- |
| `OpenEndpoints.Abstractions` | compatible | `IsAotCompatible`, no remaining IL2026/IL3050/IL2104 |
| `OpenEndpoints` | compatible with annotated remainder | remaining sites A4, A5, A6 |
| `OpenEndpoints.FluentValidation` | **not compatible** | FluentValidation uses expression trees and reflection (A7). `IsAotCompatible` is false. Implement `IRequestValidator<T>` directly for AOT hosts |
| `OpenEndpoints.AI` | **not compatible until generated factories** | `AIFunctionFactory.Create` reflects over the delegate (A8). Public surface is annotated `RequiresUnreferencedCode` / `RequiresDynamicCode` |
| `OpenEndpoints.Merge` | compatible (pending AOT run) | `OpenTransport.Validation` referenced (D4/C7); `OpenEndpoints.AotSmoke` references `OpenEndpoints.Merge` and runs a catalog merge (AOT publish unrun under build hold) |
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
| A2 | `OpenEndpointsAiServiceCollectionExtensions.AddOpenEndpointsAi` | `GetInterfaces` / `MakeGenericMethod` | generated closed `ToAIFunction` |
| A3 | `CompileToAIFunctionFactory` | `Expression.Compile` | generated lambda |
| A4 | `*Endpoint.RegisterDynamic` | generic `MapMethods` falls back to `RequestDelegateFactory`; reached only behind the dynamic-code guard and the feature switch | generated request delegates (`OpenEndpointsRuntime`) |
| A5 | `EndpointResultMappingExtensions` | `Results.Ok` serializes `object` on the dynamic path; problems still go through `Results.Problem` | generated codecs for bodies (done); problem bodies through the codecs (open) |
| A6 | `GlobalExceptionHandler` | `ProblemDetails.Extensions` of `object?` | typed extensions + generated codecs |
| A7 | `OpenEndpoints.FluentValidation` | FluentValidation | consumer `IRequestValidator<T>` |
| A8 | `OpenEndpoints.AI.AIExtensions.ToAIFunction` | `AIFunctionFactory.Create` | generated closed factories |
| A1 | removed in S6 | `ConfigureEndpoints(params Assembly[])` scanned `Assembly.GetTypes` | `AddOpenEndpointsCore()` plus the generated `AddOpenEndpoints()` |
| A9 | removed in S2 | `AddOpenApiOperationTransformer` | document is a build product |
| A12–A14 | removed in S7 | configuration binder, `object` JSON, YamlDotNet | `OpenEndpoints.Merge` rewrite |

Each remaining site is annotated with `RequiresUnreferencedCode` /
`RequiresDynamicCode` or `UnconditionalSuppressMessage` pointing here.
