// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Interfaces;

/// <summary>A record hub: the abstract record with a uuid id and bidirectional streamed updates.</summary>
/// <typeparam name="TRecord">The record type; its catalog name is <c>record.type</c>.</typeparam>
/// <typeparam name="TPatch">The patch type; its catalog name is <c>record.patch</c>.</typeparam>
public interface IRecordHub<TRecord, TPatch> : IHub
    where TRecord : class
    where TPatch : class;
