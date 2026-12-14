// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("What either side sends on the stream: both directions carry this union.")]
[DataContract]
[KnownType(typeof(AccountAuthorize))]
[KnownType(typeof(AccountConnect))]
[KnownType(typeof(AccountOpen))]
[KnownType(typeof(AccountRefused))]
[KnownType(typeof(AccountRemove))]
[KnownType(typeof(AccountSnapshot))]
public abstract record AccountStreamMessage;
