namespace Minimal.Abstractions.Errors;

public sealed record ConflictError(string FieldName, string Message) : MinimalError(Message)
{
    public required string FieldName { get; init; } = FieldName;
}
