// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Enums;

/// <summary>The call shape of a catalog operation (OpenTransport catalog 1.0, protocol section 5).</summary>
public enum OperationShapes
{
    Unary,
    ServerStream,
    ClientStream,
    Duplex,
    Push,
}
