// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.Serialization;

namespace Sample.Connectors;

[DataContract]
public sealed record AccountSummary
{
    [DataMember]
    public required long AgeMicroseconds { get; init; }

    [DataMember]
    public required Guid Id { get; init; }

    [DataMember]
    public required ConnectorKind Kind { get; init; }

    [DataMember]
    public required string Label { get; init; }

    [DataMember]
    public required AccountState State { get; init; }
}
