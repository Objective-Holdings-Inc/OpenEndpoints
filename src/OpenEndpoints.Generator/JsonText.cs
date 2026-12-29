// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenEndpoints.Generator;

/// <summary>
/// Deterministic JSON: UTF-8 (written as a C# string), <c>\n</c> line endings, 2-space indent,
/// ordinal key order is the caller's job, invariant numbers, no timestamp or path.
/// </summary>
internal sealed class JsonText
{
    private readonly StringBuilder _text = new StringBuilder();
    private int _indent;
    private bool _needsComma;
    private bool _atLineStart = true;

    internal void BeginObject()
    {
        CommaAndIndent();
        WriteRaw("{");
        _indent++;
        _needsComma = false;
        _atLineStart = false;
        NewLine();
    }

    internal void EndObject()
    {
        _indent--;
        _needsComma = false;
        if (!_atLineStart)
        {
            NewLine();
        }

        WriteRaw("}");
        _needsComma = true;
        _atLineStart = false;
    }

    internal void BeginArray()
    {
        CommaAndIndent();
        WriteRaw("[");
        _indent++;
        _needsComma = false;
        _atLineStart = false;
        NewLine();
    }

    internal void EndArray()
    {
        _indent--;
        _needsComma = false;
        if (!_atLineStart)
        {
            NewLine();
        }

        WriteRaw("]");
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Name(string name)
    {
        CommaAndIndent();
        WriteRaw(Quote(name));
        WriteRaw(": ");
        _needsComma = false;
        _atLineStart = false;
    }

    internal void String(string value)
    {
        CommaAndIndent();
        WriteRaw(Quote(value));
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Number(int value)
    {
        CommaAndIndent();
        WriteRaw(value.ToString(CultureInfo.InvariantCulture));
        _needsComma = true;
        _atLineStart = false;
    }

    internal void RawNumber(string literal)
    {
        CommaAndIndent();
        WriteRaw(literal);
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Boolean(bool value)
    {
        CommaAndIndent();
        WriteRaw(value ? "true" : "false");
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Null()
    {
        CommaAndIndent();
        WriteRaw("null");
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Strings(IReadOnlyList<string> values)
    {
        if (values.Count == 0)
        {
            EmptyArray();
            return;
        }

        BeginArray();
        for (var i = 0; i < values.Count; i++)
        {
            String(values[i]);
        }

        EndArray();
    }

    internal void EmptyArray()
    {
        CommaAndIndent();
        WriteRaw("[]");
        _needsComma = true;
        _atLineStart = false;
    }

    internal void Numbers(IReadOnlyList<int> values)
    {
        if (values.Count == 0)
        {
            EmptyArray();
            return;
        }

        BeginArray();
        for (var i = 0; i < values.Count; i++)
        {
            Number(values[i]);
        }

        EndArray();
    }

    public override string ToString() => _text.ToString();

    internal static string Quote(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (c < ' ')
                    {
                        builder.Append("\\u");
                        builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    private void CommaAndIndent()
    {
        if (_needsComma)
        {
            WriteRaw(",");
            NewLine();
        }
        else if (_atLineStart)
        {
            WriteIndent();
        }
    }

    private void NewLine()
    {
        _text.Append('\n');
        _atLineStart = true;
        WriteIndent();
    }

    private void WriteIndent()
    {
        for (var i = 0; i < _indent; i++)
        {
            _text.Append("  ");
        }

        _atLineStart = false;
    }

    private void WriteRaw(string value)
    {
        if (_atLineStart)
        {
            WriteIndent();
        }

        _text.Append(value);
        _atLineStart = false;
    }
}
