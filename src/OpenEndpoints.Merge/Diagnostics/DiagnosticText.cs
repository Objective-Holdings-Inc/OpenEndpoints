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

    /// <summary>One printable line: code, location and message.</summary>
    public static string Line(MergeDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return Printable(diagnostic.Code + " " + diagnostic.Location + " " + diagnostic.Message);
    }
}
