namespace OpenEndpoints.Abstractions;

/// <summary>
/// Validates a request before the endpoint handler runs. Return a field-to-messages
/// map to reject the request; return <see langword="null"/> when the request is valid.
/// </summary>
public interface IRequestValidator<in TRequest>
{
    ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        TRequest request,
        CancellationToken cancellationToken
    );
}
