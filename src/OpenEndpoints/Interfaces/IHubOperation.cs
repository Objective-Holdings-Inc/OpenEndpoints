using System.Net;
using OpenEndpoints.Enums;

namespace OpenEndpoints.Interfaces;

/// <summary>
/// A hub operation. Static members must be constant expressions; otherwise the generator reports
/// a diagnostic and writes no <c>services</c>.
/// </summary>
public interface IHubOperation
{
    /// <summary>The operation name; generated clients use it as the method name.</summary>
    public static abstract string Name { get; }

    /// <summary>The path segment of the operation: literals and {name} parameters joined by /.</summary>
    public static abstract string Pattern { get; }

    /// <summary>The call shape.</summary>
    public static abstract OperationShapes Shape { get; }

    /// <summary>The HTTP method of the REST projection; the channel opener of a stream.</summary>
    public static abstract EndpointMethods Method { get; }

    /// <summary>Where the operation is served, in catalog order.</summary>
    public static abstract IReadOnlyCollection<string> Transports { get; }

    /// <summary>The HTTP problem statuses the operation declares; 405 and 500 are implied.</summary>
    public static abstract IReadOnlyCollection<HttpStatusCode> Problems { get; }
}

/// <summary>A hub operation with a request frame and a response frame, and no path parameters.</summary>
public interface IHubOperation<TRequest, TResponse> : IHubOperation
    where TRequest : class
    where TResponse : class;

/// <summary>A hub operation with path parameters, a request frame and a response frame.</summary>
public interface IHubOperation<TParams, TRequest, TResponse> : IHubOperation
    where TParams : class
    where TRequest : class
    where TResponse : class;
