namespace Minimal.Abstractions.Errors;

public abstract record MinimalError(string? Message);

public static class MinimalErrorExtensions
{
    public static Exception ToException(this MinimalError error) =>
        new InvalidOperationException(error.Message);
}
