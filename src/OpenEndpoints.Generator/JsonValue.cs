// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenEndpoints.Generator;

/// <summary>
/// Tiny JSON DOM for the profile file. Sorted object keys so re-emitted extra schemas are
/// deterministic. No comments, no trailing commas.
/// </summary>
internal sealed class JsonValue
{
    internal static readonly JsonValue Null = new JsonValue(JsonKind.Null);

    private JsonValue(JsonKind kind)
    {
        Kind = kind;
        Object = null;
        Array = null;
        String = null;
        Number = null;
        Boolean = false;
    }

    internal JsonKind Kind { get; }

    internal SortedDictionary<string, JsonValue>? Object { get; private set; }

    internal List<JsonValue>? Array { get; private set; }

    internal string? String { get; private set; }

    internal string? Number { get; private set; }

    internal bool Boolean { get; private set; }

    internal static JsonValue Obj(SortedDictionary<string, JsonValue> fields)
    {
        return new JsonValue(JsonKind.Object) { Object = fields };
    }

    internal static JsonValue Arr(List<JsonValue> items)
    {
        return new JsonValue(JsonKind.Array) { Array = items };
    }

    internal static JsonValue Str(string value)
    {
        return new JsonValue(JsonKind.String) { String = value };
    }

    internal static JsonValue Num(string literal)
    {
        return new JsonValue(JsonKind.Number) { Number = literal };
    }

    internal static JsonValue Bool(bool value)
    {
        return new JsonValue(JsonKind.Bool) { Boolean = value };
    }

    internal bool TryGet(string name, out JsonValue value)
    {
        value = Null;
        if (Object is null)
        {
            return false;
        }

        return Object.TryGetValue(name, out value!);
    }

    internal string? AsString() => Kind == JsonKind.String ? String : null;

    internal bool? AsBool() => Kind == JsonKind.Bool ? Boolean : null;

    internal static bool TryParse(string text, out JsonValue value, out string error)
    {
        var parser = new Parser(text);
        if (!parser.TryParse(out value, out error))
        {
            return false;
        }

        parser.Skip();
        if (!parser.AtEnd)
        {
            error = "profile-invalid: trailing content after the JSON value";
            value = Null;
            return false;
        }

        return true;
    }

    internal void WriteTo(JsonText json)
    {
        switch (Kind)
        {
            case JsonKind.Null:
                json.Null();
                return;
            case JsonKind.Bool:
                json.Boolean(Boolean);
                return;
            case JsonKind.Number:
                json.RawNumber(Number ?? "0");
                return;
            case JsonKind.String:
                json.String(String ?? string.Empty);
                return;
            case JsonKind.Array:
                json.BeginArray();
                if (Array is not null)
                {
                    foreach (var item in Array)
                    {
                        item.WriteTo(json);
                    }
                }

                json.EndArray();
                return;
            default:
                json.BeginObject();
                if (Object is not null)
                {
                    foreach (var pair in Object)
                    {
                        json.Name(pair.Key);
                        pair.Value.WriteTo(json);
                    }
                }

                json.EndObject();
                return;
        }
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _i;

        internal Parser(string text)
        {
            _text = text;
        }

        internal bool AtEnd => _i >= _text.Length;

        internal void Skip()
        {
            while (_i < _text.Length)
            {
                var c = _text[_i];
                if (c is not (' ' or '\t' or '\n' or '\r'))
                {
                    return;
                }

                _i++;
            }
        }

        internal bool TryParse(out JsonValue value, out string error)
        {
            Skip();
            if (AtEnd)
            {
                value = Null;
                error = "profile-invalid: empty JSON";
                return false;
            }

            var c = _text[_i];
            if (c == '{')
            {
                return TryObject(out value, out error);
            }

            if (c == '[')
            {
                return TryArray(out value, out error);
            }

            if (c == '"')
            {
                return TryString(out value, out error);
            }

            if (c is 't' or 'f')
            {
                return TryBool(out value, out error);
            }

            if (c == 'n')
            {
                return TryNull(out value, out error);
            }

            if (c is '-' or >= '0' and <= '9')
            {
                return TryNumber(out value, out error);
            }

            value = Null;
            error =
                "profile-invalid: unexpected character at "
                + _i.ToString(CultureInfo.InvariantCulture);
            return false;
        }

        private bool TryObject(out JsonValue value, out string error)
        {
            _i++;
            var fields = new SortedDictionary<string, JsonValue>(StringComparer.Ordinal);
            Skip();
            if (Peek() == '}')
            {
                _i++;
                value = Obj(fields);
                error = string.Empty;
                return true;
            }

            while (true)
            {
                Skip();
                if (!TryString(out var keyValue, out error) || keyValue.String is null)
                {
                    value = Null;
                    return false;
                }

                Skip();
                if (Peek() != ':')
                {
                    value = Null;
                    error = "profile-invalid: expected ':' after object key";
                    return false;
                }

                _i++;
                if (!TryParse(out var field, out error))
                {
                    value = Null;
                    return false;
                }

                if (fields.ContainsKey(keyValue.String))
                {
                    value = Null;
                    error = "profile-invalid: duplicate key '" + keyValue.String + "'";
                    return false;
                }

                fields[keyValue.String] = field;
                Skip();
                var next = Peek();
                if (next == ',')
                {
                    _i++;
                    continue;
                }

                if (next == '}')
                {
                    _i++;
                    value = Obj(fields);
                    error = string.Empty;
                    return true;
                }

                value = Null;
                error = "profile-invalid: expected ',' or '}' in object";
                return false;
            }
        }

        private bool TryArray(out JsonValue value, out string error)
        {
            _i++;
            var items = new List<JsonValue>();
            Skip();
            if (Peek() == ']')
            {
                _i++;
                value = Arr(items);
                error = string.Empty;
                return true;
            }

            while (true)
            {
                if (!TryParse(out var item, out error))
                {
                    value = Null;
                    return false;
                }

                items.Add(item);
                Skip();
                var next = Peek();
                if (next == ',')
                {
                    _i++;
                    continue;
                }

                if (next == ']')
                {
                    _i++;
                    value = Arr(items);
                    error = string.Empty;
                    return true;
                }

                value = Null;
                error = "profile-invalid: expected ',' or ']' in array";
                return false;
            }
        }

        private bool TryString(out JsonValue value, out string error)
        {
            if (Peek() != '"')
            {
                value = Null;
                error = "profile-invalid: expected string";
                return false;
            }

            _i++;
            var builder = new StringBuilder();
            while (_i < _text.Length)
            {
                var c = _text[_i++];
                if (c == '"')
                {
                    value = Str(builder.ToString());
                    error = string.Empty;
                    return true;
                }

                if (c == '\\')
                {
                    if (_i >= _text.Length)
                    {
                        break;
                    }

                    var e = _text[_i++];
                    switch (e)
                    {
                        case '"':
                        case '\\':
                        case '/':
                            builder.Append(e);
                            break;
                        case 'b':
                            builder.Append('\b');
                            break;
                        case 'f':
                            builder.Append('\f');
                            break;
                        case 'n':
                            builder.Append('\n');
                            break;
                        case 'r':
                            builder.Append('\r');
                            break;
                        case 't':
                            builder.Append('\t');
                            break;
                        case 'u':
                            if (_i + 4 > _text.Length)
                            {
                                value = Null;
                                error = "profile-invalid: truncated unicode escape";
                                return false;
                            }

                            var hex = _text.Substring(_i, 4);
                            _i += 4;
                            if (
                                !int.TryParse(
                                    hex,
                                    NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture,
                                    out var code
                                )
                            )
                            {
                                value = Null;
                                error = "profile-invalid: bad unicode escape";
                                return false;
                            }

                            builder.Append((char)code);
                            break;
                        default:
                            value = Null;
                            error = "profile-invalid: bad string escape";
                            return false;
                    }

                    continue;
                }

                if (c < ' ')
                {
                    value = Null;
                    error = "profile-invalid: unescaped control in string";
                    return false;
                }

                builder.Append(c);
            }

            value = Null;
            error = "profile-invalid: unterminated string";
            return false;
        }

        private bool TryNumber(out JsonValue value, out string error)
        {
            var start = _i;
            if (Peek() == '-')
            {
                _i++;
            }

            if (!EatDigits())
            {
                value = Null;
                error = "profile-invalid: bad number";
                return false;
            }

            if (Peek() == '.')
            {
                _i++;
                if (!EatDigits())
                {
                    value = Null;
                    error = "profile-invalid: bad number fraction";
                    return false;
                }
            }

            if (Peek() is 'e' or 'E')
            {
                _i++;
                if (Peek() is '+' or '-')
                {
                    _i++;
                }

                if (!EatDigits())
                {
                    value = Null;
                    error = "profile-invalid: bad number exponent";
                    return false;
                }
            }

            value = Num(_text.Substring(start, _i - start));
            error = string.Empty;
            return true;
        }

        private bool TryBool(out JsonValue value, out string error)
        {
            if (Match("true"))
            {
                value = Bool(true);
                error = string.Empty;
                return true;
            }

            if (Match("false"))
            {
                value = Bool(false);
                error = string.Empty;
                return true;
            }

            value = Null;
            error = "profile-invalid: expected true or false";
            return false;
        }

        private bool TryNull(out JsonValue value, out string error)
        {
            if (Match("null"))
            {
                value = Null;
                error = string.Empty;
                return true;
            }

            value = Null;
            error = "profile-invalid: expected null";
            return false;
        }

        private bool EatDigits()
        {
            var n = 0;
            while (_i < _text.Length && _text[_i] is >= '0' and <= '9')
            {
                _i++;
                n++;
            }

            return n > 0;
        }

        private bool Match(string token)
        {
            if (_i + token.Length > _text.Length)
            {
                return false;
            }

            for (var k = 0; k < token.Length; k++)
            {
                if (_text[_i + k] != token[k])
                {
                    return false;
                }
            }

            _i += token.Length;
            return true;
        }

        private char Peek() => _i < _text.Length ? _text[_i] : '\0';
    }
}

internal enum JsonKind
{
    Null,
    Bool,
    Number,
    String,
    Array,
    Object,
}
