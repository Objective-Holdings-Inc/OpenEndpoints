// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace OpenEndpoints.Runtime;

/// <summary>
/// OT-SES-830 and OT-SES-833 on every REST endpoint: only a request with no <c>Authorization</c>
/// header is anonymous, a header that is present is judged, and every endpoint response started
/// for a request carrying <c>Authorization</c> carries <c>Cache-Control: no-store</c> (except
/// Kestrel's bare 500 after an unhandled exception, which does not invoke
/// <c>HttpResponse.OnStarting</c>). The gate answers
/// 401 <c>unauthenticated</c> with <c>WWW-Authenticate: Bearer</c> and
/// <c>Cache-Control: no-store</c> for a header that is not the one accepted form (a single
/// field, <c>Bearer</c>, one space, a non-empty b64token). On an endpoint that allows anonymous
/// callers it also answers 401 when the host's default authentication scheme did not succeed for
/// a header of that form: a failure, and "no result", because a server does not ignore a
/// credential it was given. The token is never validated here: that stays the host's handler. A
/// host with no authentication scheme or no default one fails closed with 401 on an anonymous
/// endpoint because a server does not ignore a credential it was given. An endpoint with roles
/// leaves the token to the host's challenge.
/// </summary>
internal static class CredentialGate
{
    private static readonly byte[] Problem =
        """{"type":"https://opentransport.dev/problems/unauthenticated","title":"unauthenticated","status":401}"""u8.ToArray();

    /// <summary>
    /// Wraps the endpoint's request delegate, whichever path built it. <paramref name="anonymous"/>
    /// is whether the endpoint allows anonymous callers.
    /// </summary>
    internal static void Apply(IEndpointConventionBuilder builder, bool anonymous) =>
        builder.Finally(endpoint =>
        {
            var inner = endpoint.RequestDelegate;
            if (inner is not null)
            {
                endpoint.RequestDelegate = context => InvokeAsync(context, inner, anonymous);
            }
        });

    private static async Task InvokeAsync(
        HttpContext context,
        RequestDelegate inner,
        bool anonymous
    )
    {
        if (context.Request.Headers.TryGetValue(HeaderNames.Authorization, out var values))
        {
            context.Response.OnStarting(
                static state =>
                {
                    ((HttpResponse)state).Headers.CacheControl = "no-store";
                    return Task.CompletedTask;
                },
                context.Response
            );

            if (!IsBearerForm(values) || (anonymous && await IsNotAuthenticatedAsync(context)))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer";
                context.Response.Headers.CacheControl = "no-store";
                context.Response.ContentType = "application/problem+json";
                context.Response.ContentLength = Problem.Length;
                await context.Response.BodyWriter.WriteAsync(Problem, context.RequestAborted);
                return;
            }
        }

        await inner(context);
    }

    /// <summary>
    /// One field whose value is exactly <c>Bearer</c> (that spelling), one space and a b64token of
    /// RFC 6750: one or more of letters, digits and <c>-._~+/</c>, then any number of <c>=</c>.
    /// </summary>
    internal static bool IsBearerForm(StringValues values)
    {
        if (values.Count != 1 || values[0] is not { } value)
        {
            return false;
        }

        const string Scheme = "Bearer ";
        if (!value.StartsWith(Scheme, StringComparison.Ordinal))
        {
            return false;
        }

        var token = value.AsSpan(Scheme.Length);
        var length = 0;
        while (length < token.Length && IsTokenCharacter(token[length]))
        {
            length++;
        }

        if (length == 0)
        {
            return false;
        }

        foreach (var c in token[length..])
        {
            if (c != '=')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTokenCharacter(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/';

    private static async Task<bool> IsNotAuthenticatedAsync(HttpContext context)
    {
        var schemes = context.RequestServices.GetService<IAuthenticationSchemeProvider>();
        if (schemes is null || await schemes.GetDefaultAuthenticateSchemeAsync() is not { } scheme)
        {
            return true;
        }

        return !(await context.AuthenticateAsync(scheme.Name)).Succeeded;
    }
}
