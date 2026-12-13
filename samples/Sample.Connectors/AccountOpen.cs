// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The client opens the stream; the server answers with a snapshot.")]
[DataContract]
public sealed record AccountOpen : AccountStreamMessage;
