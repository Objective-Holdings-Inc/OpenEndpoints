namespace OpenEndpoints.Abstractions;

/// <summary>
/// Includes this type in <c>components.schemas</c> even when no endpoint references it.
/// Complements profile <c>extraSchemas</c>.
/// </summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum,
    Inherited = false,
    AllowMultiple = false
)]
public sealed class IncludeInOpenApiAttribute : Attribute;
