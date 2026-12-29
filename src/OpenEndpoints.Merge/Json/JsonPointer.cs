// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text;

namespace OpenEndpoints.Merge.Json;

internal static class JsonPointer
{
    public static string Escape(string token) =>
        token
            .Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal);

    /// <summary>
    /// Decodes a single RFC 6901 JSON Pointer reference token strictly, refusing a trailing
    /// <c>~</c> or any <c>~</c> not followed by <c>'0'</c> or <c>'1'</c>.
    /// </summary>
    public static bool TryUnescape(ReadOnlySpan<char> token, out string unescaped)
    {
        if (!token.Contains('~'))
        {
            unescaped = token.ToString();
            return true;
        }

        var builder = new StringBuilder(token.Length);
        for (var i = 0; i < token.Length; i++)
        {
            if (token[i] == '~')
            {
                if (i + 1 >= token.Length)
                {
                    unescaped = string.Empty;
                    return false;
                }

                var next = token[i + 1];
                if (next == '1')
                {
                    builder.Append('/');
                    i++;
                    continue;
                }

                if (next == '0')
                {
                    builder.Append('~');
                    i++;
                    continue;
                }

                unescaped = string.Empty;
                return false;
            }

            builder.Append(token[i]);
        }

        unescaped = builder.ToString();
        return true;
    }
}
