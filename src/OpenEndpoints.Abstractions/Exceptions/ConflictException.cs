// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Abstractions.Exceptions;

public sealed class ConflictException : Exception
{
    public ConflictException() { }

    public ConflictException(string? message)
        : base(message) { }

    public ConflictException(string? message, Exception? innerException)
        : base(message, innerException) { }
}
