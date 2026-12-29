// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.Serialization;

namespace OpenEndpoints.Abstractions.Enums;

[DataContract]
public enum ValidationOutcome
{
    [EnumMember]
    None = 0,

    [EnumMember]
    Success = 1,
}

public static class ValidationOutcomeExtensions
{
    extension(ValidationOutcome result)
    {
        public bool Succeeded => result == ValidationOutcome.Success;
    }

    extension(bool result)
    {
        public ValidationOutcome ValidationOutcome =>
            result
                ? ValidationOutcome.Success
                : throw new InvalidOperationException("Cannot convert false to ValidationOutcome.");
    }
}
