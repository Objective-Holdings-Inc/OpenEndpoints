// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Globalization;
using System.Text;

namespace OpenEndpoints.Merge.Diagnostics;

/// <summary>
/// Diagnostic text for a line-based sink (the console, the MSBuild log). A diagnostic carries text
/// from its inputs (a JSON key in a location, a service id, a file name), and a control character
/// in it could end the line and forge a second one, and a bidirectional control could reorder what
/// a reader sees, so every control character, bidirectional control (U+061C, U+200E, U+200F, U+202A to
/// U+202E, U+2066 to U+2069) and Unicode line or paragraph separator (U+2028, U+2029) is written as
/// <c>\uXXXX</c>. The merge report needs no such step: its JSON writer escapes them.
/// </summary>
public static class DiagnosticText
{
    /// <summary><paramref name="text"/> with every control character escaped (see the type).</summary>
    public static string Printable(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Any(NeedsEscape))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (NeedsEscape(c))
            {
                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static bool NeedsEscape(char c) =>
        char.IsControl(c)
        || c
            is '\u061c'
                or '\u200e'
                or '\u200f'
                or >= '\u202a'
                and <= '\u202e'
                or >= '\u2066'
                and <= '\u2069'
                or '\u2028'
                or '\u2029';

    private static bool NeedsEscape(char c, bool allowLineFeed) =>
        (!allowLineFeed || c != '\n') && NeedsEscape(c);

    private static bool AnyNeedsEscape(string text, bool allowLineFeed)
    {
        foreach (var c in text)
        {
            if (NeedsEscape(c, allowLineFeed))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One printable line: code, location and message.</summary>
    public static string Line(MergeDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return Printable(diagnostic.Code + " " + diagnostic.Location + " " + diagnostic.Message);
    }

    /// <summary>
    /// Cuts <paramref name="text"/> to at most <paramref name="maxChars"/> UTF-16 code units without
    /// splitting a surrogate pair, appends <c>...</c> when truncated, and escapes every control or
    /// bidirectional character.
    /// </summary>
    internal static string Bounded(string text, int maxChars = 64)
    {
        if (text.Length <= maxChars)
        {
            return Printable(text);
        }

        var cut = char.IsHighSurrogate(text[maxChars - 1]) ? maxChars - 1 : maxChars;
        return Printable(text[..cut]) + "...";
    }

    /// <summary>
    /// Streams <paramref name="text"/> with <see cref="Printable"/> escaping and stops cleanly so
    /// the emitted result has at most <paramref name="maxLength"/> UTF-16 code units plus
    /// <c>...</c> when truncated, never splitting a surrogate pair or <c>\uXXXX</c> escape.
    /// </summary>
    internal static string BoundedPrintable(string text, int maxLength = 256) =>
        BoundedPrintableCore(text, maxLength, allowLineFeed: false);

    private static string BoundedPrintableCore(string text, int maxLength, bool allowLineFeed)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (maxLength <= 0)
        {
            return text.Length == 0 ? string.Empty : "...";
        }

        if (text.Length <= maxLength && !AnyNeedsEscape(text, allowLineFeed))
        {
            return text;
        }

        var builder = new StringBuilder(Math.Min(text.Length, maxLength) + 4);
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (NeedsEscape(c, allowLineFeed))
            {
                if (builder.Length + 6 > maxLength)
                {
                    builder.Append("...");
                    return builder.ToString();
                }

                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                i++;
            }
            else if (
                char.IsHighSurrogate(c)
                && i + 1 < text.Length
                && char.IsLowSurrogate(text[i + 1])
            )
            {
                if (builder.Length + 2 > maxLength)
                {
                    builder.Append("...");
                    return builder.ToString();
                }

                builder.Append(c);
                builder.Append(text[i + 1]);
                i += 2;
            }
            else
            {
                if (builder.Length + 1 > maxLength)
                {
                    builder.Append("...");
                    return builder.ToString();
                }

                builder.Append(c);
                i++;
            }
        }

        return builder.ToString();
    }

    internal static string? BoundedSource(string? source) =>
        source is null ? null : BoundedPrintable(source, 256);

    internal static string NormalizeBounded(string text, int maxLength = 256) =>
        NormalizeBoundedCore(text, maxLength, allowLineFeed: false);

    internal static string? NormalizeBoundedSource(string? source) =>
        source is null ? null : NormalizeBounded(source, 256);

    internal static string? NormalizeBoundedDiff(string? diff, int maxLength = 2048) =>
        diff is null ? null : NormalizeBoundedCore(diff, maxLength, allowLineFeed: true);

    private static string NormalizeBoundedCore(string text, int maxLength, bool allowLineFeed)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (
            maxLength >= 0
            && (
                text.Length <= maxLength
                || (
                    (long)text.Length <= (long)maxLength + 3L
                    && text.EndsWith("...", StringComparison.Ordinal)
                )
            )
            && !AnyNeedsEscape(text, allowLineFeed)
        )
        {
            return text;
        }

        return BoundedPrintableCore(text, maxLength, allowLineFeed);
    }

    /// <summary>
    /// Streams <paramref name="token"/> as one RFC 6901 JSON pointer token directly into
    /// <paramref name="builder"/>, bounding both the token (<paramref name="maxTokenLength"/>) and
    /// the whole pointer (<paramref name="maxPointerLength"/>) without ever splitting a surrogate
    /// pair, <c>~0</c>/<c>~1</c>, or <c>\uXXXX</c> escape. Returns <see langword="false"/> when
    /// the overall pointer budget is reached.
    /// </summary>
    internal static bool TryAppendBoundedPointerToken(
        StringBuilder builder,
        string token,
        int maxPointerLength = 256,
        int maxTokenLength = 64
    )
    {
        var tokenWritten = 0;
        var i = 0;
        while (i < token.Length)
        {
            var c = token[i];
            int step;
            var isSurrogatePair = false;
            if (c is '~' or '/')
            {
                step = 2;
            }
            else if (NeedsEscape(c))
            {
                step = 6;
            }
            else if (
                char.IsHighSurrogate(c)
                && i + 1 < token.Length
                && char.IsLowSurrogate(token[i + 1])
            )
            {
                step = 2;
                isSurrogatePair = true;
            }
            else
            {
                step = 1;
            }

            if (builder.Length + step > maxPointerLength)
            {
                builder.Append("...");
                return false;
            }

            if (tokenWritten + step > maxTokenLength)
            {
                builder.Append("...");
                return builder.Length < maxPointerLength;
            }

            if (c == '~')
            {
                builder.Append("~0");
                i++;
            }
            else if (c == '/')
            {
                builder.Append("~1");
                i++;
            }
            else if (NeedsEscape(c))
            {
                builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                i++;
            }
            else if (isSurrogatePair)
            {
                builder.Append(c);
                builder.Append(token[i + 1]);
                i += 2;
            }
            else
            {
                builder.Append(c);
                i++;
            }

            tokenWritten += step;
        }

        return true;
    }

    /// <summary>
    /// Appends <paramref name="segment"/> to <paramref name="builder"/> up to
    /// <paramref name="maxLength"/> UTF-16 code units without splitting a surrogate pair,
    /// <c>~0</c>/<c>~1</c>, or <c>\uXXXX</c> escape, appending <c>...</c> and returning
    /// <see langword="false"/> if truncated.
    /// </summary>
    internal static bool TryAppendBounded(
        StringBuilder builder,
        string segment,
        int maxLength = 256
    )
    {
        if (builder.Length + segment.Length > maxLength)
        {
            var remaining = maxLength - builder.Length;
            if (remaining > 0)
            {
                var cut = Math.Min(remaining, segment.Length);
                if (cut > 0 && cut < segment.Length && char.IsHighSurrogate(segment[cut - 1]))
                {
                    cut--;
                }

                if (cut > 0 && segment[cut - 1] == '~')
                {
                    cut--;
                }

                var searchStart = Math.Max(0, cut - 5);
                for (var back = cut - 1; back >= searchStart; back--)
                {
                    if (segment[back] == '\\')
                    {
                        cut = back;
                        break;
                    }
                }

                if (cut > 0)
                {
                    builder.Append(segment, 0, cut);
                }
            }

            builder.Append("...");
            return false;
        }

        builder.Append(segment);
        return true;
    }

    /// <summary>
    /// Formats a path of object keys and array indices as a bounded RFC 6901 JSON pointer, cutting
    /// at <paramref name="maxPointerLength"/> UTF-16 code units without splitting a surrogate pair,
    /// <c>~0</c>/<c>~1</c>, or <c>\uXXXX</c> escape.
    /// </summary>
    internal static string FormatPath(
        List<(string? Key, int Index)> path,
        int maxPointerLength = 256
    )
    {
        if (path.Count == 0)
        {
            return "/";
        }

        var builder = new StringBuilder();
        foreach (var (key, index) in path)
        {
            if (!TryAppendBounded(builder, "/", maxPointerLength))
            {
                break;
            }

            var ok = key is null
                ? TryAppendBounded(
                    builder,
                    index.ToString(CultureInfo.InvariantCulture),
                    maxPointerLength
                )
                : TryAppendBoundedPointerToken(builder, key, maxPointerLength);
            if (!ok)
            {
                break;
            }
        }

        return builder.ToString();
    }
}

/// <summary>
/// Bounds repetitive conflict diagnostics to <see cref="MAX_LISTED"/> entries plus one closing
/// summary diagnostic, allowing callers to skip expensive formatting once full.
/// </summary>
internal sealed class DiagnosticCap(
    ICollection<MergeDiagnostic> target,
    string code,
    string noun,
    MergeSeverity severity = MergeSeverity.Error
)
{
    public const int MAX_LISTED = 100;

    private int _count;

    public bool IsFull => _count >= MAX_LISTED;

    public void Record(MergeDiagnostic diagnostic)
    {
        if (_count < MAX_LISTED)
        {
            var boundedA = DiagnosticText.BoundedSource(diagnostic.SourceA);
            var boundedB = DiagnosticText.BoundedSource(diagnostic.SourceB);
            if (
                !ReferenceEquals(boundedA, diagnostic.SourceA)
                || !ReferenceEquals(boundedB, diagnostic.SourceB)
            )
            {
                diagnostic = diagnostic with { SourceA = boundedA, SourceB = boundedB };
            }

            target.Add(diagnostic);
        }

        _count++;
    }

    public void CountOnly() => _count++;

    public void Close()
    {
        if (_count > MAX_LISTED)
        {
            var extra = _count - MAX_LISTED;
            var plural =
                extra == 1 ? noun
                : noun.EndsWith('s', StringComparison.Ordinal)
                || noun.EndsWith('x', StringComparison.Ordinal)
                || noun.EndsWith('z', StringComparison.Ordinal)
                || noun.EndsWith("ch", StringComparison.Ordinal)
                || noun.EndsWith("sh", StringComparison.Ordinal)
                    ? noun + "es"
                : noun + "s";
            var verb = extra == 1 ? "is" : "are";
            target.Add(
                new MergeDiagnostic(
                    code,
                    severity,
                    "/",
                    $"{extra.ToString(CultureInfo.InvariantCulture)} further {plural} {verb} not listed."
                )
            );
        }
    }
}
