// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The server asks the user to authorize an account at a URL.")]
[DataContract]
public sealed record AccountAuthorize : AccountStreamMessage
{
    [DataMember]
    public required Guid AccountId { get; init; }

    [DataMember]
    public required Uri AuthorizeUrl { get; init; }
}
