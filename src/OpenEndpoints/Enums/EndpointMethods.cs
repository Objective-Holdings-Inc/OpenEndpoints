// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Enums;

public enum EndpointMethods
{
    Get,
    Post,
    Put,
    Delete,
    Patch,
    FormPost,
}

public static class EndpointMethodsExtensions
{
    public static RequestLocations ToRequestLocation(this EndpointMethods method) =>
        method switch
        {
            EndpointMethods.Get or EndpointMethods.Delete => RequestLocations.Parameters,
            EndpointMethods.Post or EndpointMethods.Put or EndpointMethods.Patch =>
                RequestLocations.Body,
            EndpointMethods.FormPost => RequestLocations.Form,
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };

    public static HttpMethod ToHttpMethod(this EndpointMethods method) =>
        method switch
        {
            EndpointMethods.Get => HttpMethod.Get,
            EndpointMethods.Post or EndpointMethods.FormPost => HttpMethod.Post,
            EndpointMethods.Put => HttpMethod.Put,
            EndpointMethods.Delete => HttpMethod.Delete,
            EndpointMethods.Patch => HttpMethod.Patch,
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };
}
