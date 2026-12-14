// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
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

    /// <summary>
    /// Recognizes the exception a host's data store throws when a write lost to another write
    /// of the same record (an optimistic-concurrency failure). A match answers 409 with the fixed
    /// title <c>record-changed</c> and never the exception's text, which names store keys and
    /// change vectors. <see langword="null"/> (the default) recognizes nothing, so the library
    /// takes no dependency on any store client. Example:
    /// <c>options.IsWriteConflict = static e =&gt; e is MyStore.ConcurrencyException;</c>
    /// </summary>
    public Func<Exception, bool>? IsWriteConflict { get; set; }
}
