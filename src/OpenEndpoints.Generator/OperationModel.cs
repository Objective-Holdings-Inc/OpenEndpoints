// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;

namespace OpenEndpoints.Generator;

internal sealed class OperationModel
{
    internal OperationModel(
        string path,
        EndpointModel endpoint,
        IReadOnlyList<ParameterModel> parameters,
        SchemaRef? body,
        string bodyMediaType,
        SchemaRef? success,
        string successMediaType
    )
    {
        Path = path;
        Endpoint = endpoint;
        Parameters = parameters;
        Body = body;
        BodyMediaType = bodyMediaType;
        Success = success;
        SuccessMediaType = successMediaType;
    }

    internal string Path { get; }

    internal EndpointModel Endpoint { get; }

    internal IReadOnlyList<ParameterModel> Parameters { get; }

    internal SchemaRef? Body { get; }

    internal string BodyMediaType { get; }

    internal SchemaRef? Success { get; }

    internal string SuccessMediaType { get; }

    internal string HttpMethod => Endpoint.HttpMethod;

    internal int SuccessStatus => Endpoint.SuccessStatus;
}

internal readonly struct ParameterModel
{
    internal ParameterModel(string name, string @in, bool required, SchemaRef schema)
    {
        Name = name;
        In = @in;
        Required = required;
        Schema = schema;
    }

    internal string Name { get; }

    internal string In { get; }

    internal bool Required { get; }

    internal SchemaRef Schema { get; }
}
