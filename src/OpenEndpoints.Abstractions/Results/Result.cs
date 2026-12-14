// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Security;
using OpenEndpoints.Abstractions.Exceptions;

namespace OpenEndpoints.Abstractions.Results;

[SuppressMessage(
    "Usage",
    "CA2225:Operator overloads have named alternates",
    Justification = "The union declaration synthesizes one implicit conversion per case; a case is built by assignment, not by a named method."
)]
public readonly union Result<TSuccess>(TSuccess, Outcome)
{
    [SuppressMessage(
        "Design",
        "CA1065:Do not raise exceptions in unexpected locations",
        Justification = "Reading the success arm of a failed result is a programming error; Failure says which arm is set."
    )]
    public TSuccess Success =>
        Value is TSuccess success
            ? success
            : throw new InvalidOperationException("Result does not contain a success value.");

    public bool Failure => Value is Outcome;

    [SuppressMessage(
        "Design",
        "CA1065:Do not raise exceptions in unexpected locations",
        Justification = "Reading the error arm of a successful result is a programming error; Failure says which arm is set."
    )]
    public Outcome Error =>
        Value as Outcome
        ?? throw new InvalidOperationException("Result does not contain an error value.");

    public static implicit operator Result<TSuccess>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            NotFoundException => new NotFound(exception.Message),
            ConflictException => new Conflict(detail: exception.Message),
            UnauthorizedAccessException or SecurityException => new Forbidden(exception.Message),
            _ => new InternalServerError(exception.Message),
        };
    }
}
