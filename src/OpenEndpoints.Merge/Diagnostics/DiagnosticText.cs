using System.Globalization;
using System.Text;

namespace OpenEndpoints.Merge.Diagnostics;

/// <summary>
/// Diagnostic text for a line-based sink (the console, the MSBuild log). A diagnostic carries text
/// from its inputs (a JSON key in a location, a service id, a file name), and a control character
/// in it could end the line and forge a second one, so every control character is written as
/// <c>\uXXXX</c>. The merge report needs no such step: its JSON writer escapes them.
/// </summary>
public static class DiagnosticText
{
    /// <summary><paramref name="text"/> with every control character escaped.</summary>
    public static string Printable(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Any(char.IsControl))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (char.IsControl(c))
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

    /// <summary>One printable line: code, location and message.</summary>
    public static string Line(MergeDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return Printable(diagnostic.Code + " " + diagnostic.Location + " " + diagnostic.Message);
    }
}
