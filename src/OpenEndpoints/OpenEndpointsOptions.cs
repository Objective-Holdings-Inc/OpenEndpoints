namespace OpenEndpoints;

/// <summary>
/// Host options for the endpoint library. <see cref="DetailedErrors"/> defaults to
/// <see cref="Microsoft.Extensions.Hosting.IHostEnvironment.IsDevelopment"/> when
/// endpoints are registered; hosts that need detail in other environments set it
/// explicitly.
/// </summary>
public sealed class OpenEndpointsOptions
{
    /// <summary>
    /// When true, problem details include the exception type and message. When false,
    /// clients receive a fixed text per status so exception text cannot leak identifiers
    /// or personal data. The full exception stays in the server log under the request id
    /// the response carries.
    /// </summary>
    public bool DetailedErrors { get; set; }
}
