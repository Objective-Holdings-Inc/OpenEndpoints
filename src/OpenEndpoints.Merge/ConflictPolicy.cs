// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge;

public enum SchemaConflictPolicy
{
    Error = 0,
    Prefix = 1,
}

public enum OperationIdConflictPolicy
{
    Error = 0,
    Prefix = 1,
}
