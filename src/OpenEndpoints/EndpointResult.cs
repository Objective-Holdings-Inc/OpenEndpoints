using System.Runtime.CompilerServices;

using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;

using MinimalEndpoints.Errors;

namespace MinimalEndpoints;

public interface IEndpointResponseUnion : IUnion
{
}


public interface IEndpointResponseUnion<TSuccess> : IEndpointResponseUnion
{
}

public readonly union EndpointErrorResult(ConflictError, NotFoundError, NotFoundOrSecurityError, SecurityError, ValidationError, BadRequestError, TimeoutError) : IEndpointResponseUnion
{

}

public readonly union CommonHttpErrors(ConflictError, NotFoundError, NotFoundOrSecurityError, SecurityError, ValidationError, BadRequestError, TimeoutError) : IEndpointResponseUnion
{
}

/// <summary>
/// Closed HTTP handler outcome. Map to ProblemDetails — never serialize this union to clients.
/// </summary>
public readonly union EndpointResult<TSuccess>(TSuccess, ConflictError, NotFoundError, NotFoundOrSecurityError, SecurityError, ValidationError, BadRequestError, TimeoutError) : IEndpointResponseUnion<TSuccess>

{
	public static implicit operator EndpointResult<TSuccess>(CommonHttpErrors error) =>
		error.Value switch
		{
			ConflictError value => value,
			NotFoundError value => value,
			NotFoundOrSecurityError value => value,
			SecurityError value => value,
			ValidationError value => value,
			BadRequestError value => value,
			TimeoutError value => value,
			_ => throw new InvalidOperationException("Unexpected common HTTP error."),
		};
}

/// <summary>
/// Compatibility shape for endpoints that have not yet migrated from the legacy
/// success/error generic result. New endpoints should use <see cref="EndpointSuccessResult"/>.
/// </summary>
public readonly union EndpointResult<TSuccess, TError>(TSuccess, ConflictError, NotFoundError, NotFoundOrSecurityError, SecurityError, ValidationError, BadRequestError, TimeoutError) : IEndpointResponseUnion<TSuccess>
{
	public static implicit operator EndpointResult<TSuccess, TError>(CommonHttpErrors error) =>
		error.Value switch
		{
			ConflictError value => value,
			NotFoundError value => value,
			NotFoundOrSecurityError value => value,
			SecurityError value => value,
			ValidationError value => value,
			BadRequestError value => value,
			TimeoutError value => value,
			_ => throw new InvalidOperationException("Unexpected common HTTP error."),
		};
}

public readonly union EndpointSuccessResult(SuccessOutcome, ConflictError, NotFoundError, NotFoundOrSecurityError, SecurityError, ValidationError, BadRequestError, TimeoutError) : IEndpointResponseUnion<SuccessOutcome>
{
	public static implicit operator EndpointSuccessResult(CommonHttpErrors error) =>
		error.Value switch
		{
			ConflictError value => value,
			NotFoundError value => value,
			NotFoundOrSecurityError value => value,
			SecurityError value => value,
			ValidationError value => value,
			BadRequestError value => value,
			TimeoutError value => value,
			_ => throw new InvalidOperationException("Unexpected common HTTP error."),
		};
}

