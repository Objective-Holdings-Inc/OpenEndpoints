// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge.Documents;

public static class DocumentKindNames
{
    public const string OpenApi = "openapi";
    public const string OpenTransport = "opentransport";

    public static string Normalize(string kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (
            kind.Equals("OpenApi", StringComparison.OrdinalIgnoreCase)
            || kind.Equals("openapi", StringComparison.OrdinalIgnoreCase)
        )
        {
            return OpenApi;
        }

        if (
            kind.Equals("OpenTransportApi", StringComparison.OrdinalIgnoreCase)
            || kind.Equals("opentransport", StringComparison.OrdinalIgnoreCase)
            || kind.Equals("OpenTransport", StringComparison.OrdinalIgnoreCase)
        )
        {
            return OpenTransport;
        }

        return kind.Trim();
    }
}
