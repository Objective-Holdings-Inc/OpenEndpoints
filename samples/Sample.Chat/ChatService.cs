// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Interfaces;

namespace Sample.Chat;

public sealed class ChatService : ICatalogService
{
    public static string Id => "chat";

    public static string Pattern => "v1";

    public static string Mount => "chat";

    public static IReadOnlyCollection<Enum>? Roles => null;

    public static void RegisterHubs()
    {
        MessagesHub.Register();
    }
}
