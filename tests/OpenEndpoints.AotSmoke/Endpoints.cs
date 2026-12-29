// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Routing;
using OpenEndpoints.Abstractions;
using OpenEndpoints.Endpoints;
using OpenEndpoints.Enums;
using OpenEndpoints.Interfaces;
using OpenEndpoints.Models;

namespace OpenEndpoints.AotSmoke;

public static class Known
{
    public static readonly Guid ItemId = new("0190a5c4-8a3e-7b2c-9d10-4e5f6a7b8c9d");

    public static ItemDto Item(string? note = null) =>
        new()
        {
            Id = ItemId,
            Name = "Ada",
            Count = 2,
            Note = note,
        };
}

public sealed class ItemsGroup : Group<ItemsGroup>, IGroup<ItemsGroup>
{
    public static string Pattern => "/items";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder)
    {
        ListItemsEndpoint.Register(builder);
        CreateItemEndpoint.Register(builder);
    }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder)
    {
        ItemGroup.Register(builder);
    }
}

public sealed class ItemGroup : Group<ItemGroup>, IGroup<ItemGroup>
{
    public static string Pattern => "/{id:guid}";

    public static void RegisterEndpoints(IEndpointRouteBuilder builder)
    {
        GetItemEndpoint.Register(builder);
        DeleteItemEndpoint.Register(builder);
        DownloadItemEndpoint.Register(builder);
    }

    public static void RegisterSubGroups(IEndpointRouteBuilder builder) { }
}

public sealed class HealthEndpoint : ResponseEndpoint<HealthEndpoint, HealthDto>, IEndpoint
{
    public static string Pattern => "/health";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "Health";

    public static string DisplayName => "Health";

    public static string Description => "Answers ok.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<HealthDto>> HandleAsync(
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<HealthDto>>(new HealthDto { Ok = true });
}

public sealed class ListItemsEndpoint : ResponseEndpoint<ListItemsEndpoint, ItemPage>, IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "ListItems";

    public static string DisplayName => "List items";

    public static string Description => "Lists the items.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<ItemPage>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<ItemPage>>(
            new ItemPage { Items = [Known.Item()], Total = 1 }
        );
}

public sealed class CreateItemEndpoint
    : RequestResponseEndpoint<CreateItemEndpoint, CreateItemRequest, ItemDto>,
        IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Post;

    public static string Name => "CreateItem";

    public static string DisplayName => "Create item";

    public static string Description => "Creates an item.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.Conflict];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<ItemDto>> HandleAsync(
        CreateItemRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        EndpointResult<ItemDto> result =
            request.Name == "Taken"
                ? new Conflict(nameof(CreateItemRequest.Name))
                : Known.Item() with
                {
                    Name = request.Name,
                    Count = request.Count,
                };
        return ValueTask.FromResult(result);
    }
}

public sealed class CreateItemValidator : IRequestValidator<CreateItemRequest>
{
    public ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        CreateItemRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyDictionary<string, string[]>? errors =
            request.Name.Length == 0
                ? new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["name"] = ["Name is required."],
                }
                : null;
        return ValueTask.FromResult(errors);
    }
}

public sealed class GetItemEndpoint
    : RequestResponseEndpoint<GetItemEndpoint, GetItemRequest, ItemDto>,
        IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "GetItem";

    public static string DisplayName => "Get item";

    public static string Description => "Gets one item.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<ItemDto>> HandleAsync(
        GetItemRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        EndpointResult<ItemDto> result =
            request.Id != Known.ItemId
                ? new NotFound("No such item.")
                : Known.Item(
                    request.Verbose == true
                        ? $"view={request.View?.ToString() ?? "none"};tenant={request.Tenant ?? "none"}"
                        : null
                );
        return ValueTask.FromResult(result);
    }
}

public sealed class DeleteItemEndpoint : RequestEndpoint<DeleteItemEndpoint, ItemKey>, IEndpoint
{
    public static string Pattern => "";

    public static EndpointMethods Method => EndpointMethods.Delete;

    public static string Name => "DeleteItem";

    public static string DisplayName => "Delete item";

    public static string Description => "Deletes one item.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [HttpStatusCode.NotFound];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointSuccessResult> HandleAsync(
        ItemKey request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        EndpointSuccessResult result =
            request.Id == Known.ItemId
                ? OpenEndpoints.Abstractions.Enums.SuccessOutcome.Success
                : new NotFound("No such item.");
        return ValueTask.FromResult(result);
    }
}

public sealed class DownloadItemEndpoint
    : RequestFileResponseEndpoint<DownloadItemEndpoint, ItemKey>,
        IEndpoint
{
    public static string Pattern => "/file";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "DownloadItem";

    public static string DisplayName => "Download item";

    public static string Description => "Downloads one item as text.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        ItemKey request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse
            {
                Stream = new MemoryStream(Encoding.UTF8.GetBytes("item " + request.Id)),
                ContentType = "text/plain",
                FileName = "item.txt",
            }
        );
    }
}

public sealed class ReportEndpoint : FileResponseEndpoint<ReportEndpoint>, IEndpoint
{
    public static string Pattern => "/report";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "Report";

    public static string DisplayName => "Report";

    public static string Description => "Downloads the report.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<FileResponse>> HandleAsync(
        CancellationToken cancellationToken
    ) =>
        ValueTask.FromResult<EndpointResult<FileResponse>>(
            new FileResponse { Stream = new MemoryStream("report"u8.ToArray()), FileName = "r.bin" }
        );
}

public sealed class UploadEndpoint
    : RequestResponseEndpoint<UploadEndpoint, UploadRequest, ItemDto>,
        IEndpoint
{
    public static string Pattern => "/uploads";

    public static EndpointMethods Method => EndpointMethods.FormPost;

    public static string Name => "Upload";

    public static string DisplayName => "Upload";

    public static string Description => "Uploads a file as an item.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<ItemDto>> HandleAsync(
        UploadRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult<EndpointResult<ItemDto>>(
            Known.Item() with
            {
                Name = request.Name,
                Count = (int)request.File.Length,
            }
        );
    }
}

public sealed class FailEndpoint : ResponseEndpoint<FailEndpoint, HealthDto>, IEndpoint
{
    public const string SECRET = "store-key-42";

    public static string Pattern => "/fail";

    public static EndpointMethods Method => EndpointMethods.Get;

    public static string Name => "Fail";

    public static string DisplayName => "Fail";

    public static string Description => "Throws.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<HealthDto>> HandleAsync(
        CancellationToken cancellationToken
    ) => throw new NotSupportedException("Document " + SECRET + " is broken.");
}

public sealed class EchoQuoteEndpoint
    : RequestResponseEndpoint<EchoQuoteEndpoint, Quote, Quote>,
        IEndpoint
{
    public static string Pattern => "/quotes";

    public static EndpointMethods Method => EndpointMethods.Post;

    public static string Name => "EchoQuote";

    public static string DisplayName => "Echo quote";

    public static string Description =>
        "Echoes a quote: decimal members through the decimal128 codec.";

    public static IReadOnlyCollection<HttpStatusCode> Problems => [];

    public static IReadOnlyCollection<Enum>? Roles => null;

    public override ValueTask<EndpointResult<Quote>> HandleAsync(
        Quote request,
        CancellationToken cancellationToken
    ) => ValueTask.FromResult<EndpointResult<Quote>>(request);
}

// A hub whose operations list the session pair only (OT-CAT-061): the generated MapOpenEndpoints()
// answers 405 not-allowed at their composed paths, /v1/local/latest and /v1/local/follow.
public sealed class LocalService : ICatalogService
{
    public static string Id => "local";

    public static string Pattern => "v1";

    public static string Mount => "local";

    public static IReadOnlyCollection<Enum>? Roles => null;

    public static void RegisterHubs()
    {
        LocalHub.Register();
    }
}

public sealed class LocalHub : Hub<LocalHub>, IHub
{
    public static string Id => "local";

    public static string Pattern => "local";

    public static IReadOnlyCollection<Enum>? Roles => null;

    internal sealed class LatestOperation : IHubOperation<HealthDto, HealthDto>
    {
        public static string Name => "Latest";

        public static string Pattern => "latest";

        public static OperationShapes Shape => OperationShapes.Unary;

        public static EndpointMethods Method => EndpointMethods.Get;

        public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];

        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    }

    internal sealed class FollowOperation : IHubOperation<HealthDto, HealthDto>
    {
        public static string Name => "Follow";

        public static string Pattern => "follow";

        public static OperationShapes Shape => OperationShapes.ServerStream;

        public static EndpointMethods Method => EndpointMethods.Post;

        public static IReadOnlyCollection<string> Transports => ["websocket", "webtransport"];

        public static IReadOnlyCollection<HttpStatusCode> Problems => [];
    }
}
