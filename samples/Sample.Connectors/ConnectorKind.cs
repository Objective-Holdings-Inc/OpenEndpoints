// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.Serialization;

namespace Sample.Connectors;

[DataContract]
public enum ConnectorKind
{
    [EnumMember]
    Mail = 0,

    [EnumMember]
    Calendar = 1,

    [EnumMember]
    Storage = 2,
}
