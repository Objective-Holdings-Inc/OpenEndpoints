// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Abstractions.Enums;

namespace OpenEndpoints;

public interface IEndpointResponseUnion : IUnion { }

public interface IEndpointResponseUnion<TSuccess> : IEndpointResponseUnion { }

/// <summary>
/// Closed HTTP handler outcome: the success value or any named <see cref="Outcome"/>.
/// Map to ProblemDetails — never serialize this union to clients.
/// </summary>
[SuppressMessage(
    "Usage",
    "CA2225:Operator overloads have named alternates",
    Justification = "The union declaration synthesizes one implicit conversion per case; a case is built by assignment, not by a named method."
)]
public readonly union EndpointResult<TSuccess>(TSuccess, Outcome)
    : IEndpointResponseUnion<TSuccess> { }

/// <summary>
/// Handler outcome for endpoints that return no payload on success.
/// </summary>
[SuppressMessage(
    "Usage",
    "CA2225:Operator overloads have named alternates",
    Justification = "The union declaration synthesizes one implicit conversion per case; a case is built by assignment, not by a named method."
)]
public readonly union EndpointSuccessResult(SuccessOutcome, Outcome)
    : IEndpointResponseUnion<SuccessOutcome> { }
