// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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
