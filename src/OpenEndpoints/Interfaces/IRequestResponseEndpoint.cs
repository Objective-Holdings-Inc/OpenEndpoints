// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Interfaces;

public interface IRequestResponseEndpoint<in TEndpoint, in TRequest, TSuccess>
    where TEndpoint : IRequestResponseEndpoint<TEndpoint, TRequest, TSuccess>, IEndpoint
{
    public ValueTask<EndpointResult<TSuccess>> HandleAsync(
        TRequest request,
        CancellationToken cancellationToken
    );
}
