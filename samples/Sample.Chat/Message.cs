// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.Serialization;

namespace Sample.Chat;

[DataContract]
public sealed record Message
{
    [property: DataMember(Order = 0)]
    public Guid Id { get; init; }

    [property: DataMember(Order = 1)]
    public required string Text { get; init; }
}
