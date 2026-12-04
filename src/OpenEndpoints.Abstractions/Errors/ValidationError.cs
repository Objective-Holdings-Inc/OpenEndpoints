using System.Text.Json.Serialization;

namespace Minimal.Abstractions.Errors;

/// <summary>
/// Input validation failure — maps to HTTP 400 ValidationProblem.
/// </summary>
[method: JsonConstructor]
public sealed record ValidationError(Dictionary<string, string[]> Errors, string? Message = null)
    : MinimalError(Message)
{
    public ValidationError(string message)
        : this([with(StringComparer.Ordinal)], message) { }
}
