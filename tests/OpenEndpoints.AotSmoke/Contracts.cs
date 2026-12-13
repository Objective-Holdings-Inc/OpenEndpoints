// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Runtime.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace OpenEndpoints.AotSmoke;

// Request and response types of the smoke: JSON bodies are [DataContract] records, so the
// generator writes their codecs (D10); parameter and form requests are bound by generated code.

[DataContract]
public sealed record HealthDto
{
    [DataMember]
    public required bool Ok { get; init; }
}

[DataContract]
public sealed record ItemDto
{
    [DataMember]
    public required Guid Id { get; init; }

    [DataMember]
    public required string Name { get; init; }

    [DataMember]
    public required int Count { get; init; }

    [DataMember]
    public string? Note { get; init; }
}

[DataContract]
public sealed record ItemPage
{
    [DataMember]
    public required IReadOnlyList<ItemDto> Items { get; init; }

    [DataMember]
    public required int Total { get; init; }
}

[DataContract]
public sealed record CreateItemRequest
{
    [DataMember]
    public required string Name { get; init; }

    [DataMember]
    public required int Count { get; init; }
}

public enum ItemView
{
    Brief,
    Full,
}

public sealed record GetItemRequest
{
    public required Guid Id { get; init; }

    public bool? Verbose { get; init; }

    public ItemView? View { get; init; }

    [FromHeader(Name = "X-Tenant")]
    public string? Tenant { get; init; }
}

public sealed record ItemKey
{
    public required Guid Id { get; init; }
}

public sealed record UploadRequest
{
    public required string Name { get; init; }

    public required IFormFile File { get; init; }
}

[DataContract]
public sealed record Quote
{
    [DataMember]
    public required decimal Amount { get; init; }

    [DataMember]
    public decimal? Discount { get; init; }

    [DataMember]
    public required IReadOnlyList<decimal> Tiers { get; init; }
}
