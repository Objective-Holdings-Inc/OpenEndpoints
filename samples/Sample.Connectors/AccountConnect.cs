// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The client asks to connect a new account.")]
[DataContract]
public sealed record AccountConnect : AccountStreamMessage
{
    [DataMember]
    public required ConnectorKind Kind { get; init; }

    [DataMember]
    public required string Label { get; init; }
}
