// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Interfaces;

namespace OpenEndpoints.AI;

public interface IAIEndpoint<TEndpoint, TRequest, TResponse>
    : IRequestResponseEndpoint<TEndpoint, TRequest, TResponse>
    where TEndpoint : IRequestResponseEndpoint<TEndpoint, TRequest, TResponse>, IEndpoint
{
    public string AIUsageDescription { get; }
}
