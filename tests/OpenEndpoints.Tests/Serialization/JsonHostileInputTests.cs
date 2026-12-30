// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Text;
using OpenEndpoints.Serialization;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests.Serialization;

/// <summary>
/// Strict JSON hostile-input bounds: nesting depth, UTF-8/surrogate checks, malformed tokens,
/// truncated values, trailing bytes, non-canonical escapes, and scalar length ceilings.
/// </summary>
public sealed class JsonHostileInputTests
{
    [Test]
    public async Task Depth_limit_accepts_64_nested_arrays_and_rejects_65()
    {
        var depth64 = BuildNestedArrays(WireLimits.MAX_DEPTH);
        var depth65 = BuildNestedArrays(WireLimits.MAX_DEPTH + 1);

        await Assert.That(ReadNestedArrays(depth64)).IsEqualTo(WireReason.None);
        await Assert.That(ReadNestedArrays(depth65)).IsEqualTo(WireReason.Depth);
        await Assert.That(ReadJsonTree(depth64)).IsEqualTo(WireReason.None);
        await Assert.That(ReadJsonTree(depth65)).IsEqualTo(WireReason.Depth);
    }

    [Test]
    public async Task Depth_limit_accepts_64_nested_objects_and_rejects_65()
    {
        var shape = new ObjectShape("next");
        var depth64 = BuildNestedObjects(WireLimits.MAX_DEPTH);
        var depth65 = BuildNestedObjects(WireLimits.MAX_DEPTH + 1);

        await Assert.That(ReadNestedObjects(depth64, shape)).IsEqualTo(WireReason.None);
        await Assert.That(ReadNestedObjects(depth65, shape)).IsEqualTo(WireReason.Depth);
    }

    [Test]
    public async Task Writer_depth_limit_accepts_64_and_rejects_65()
    {
        await Assert.That(WriteNestedArrays(WireLimits.MAX_DEPTH)).IsEqualTo(WireReason.None);
        await Assert.That(WriteNestedArrays(WireLimits.MAX_DEPTH + 1)).IsEqualTo(WireReason.Depth);
        await Assert.That(WriteNestedObjects(WireLimits.MAX_DEPTH)).IsEqualTo(WireReason.None);
        await Assert.That(WriteNestedObjects(WireLimits.MAX_DEPTH + 1)).IsEqualTo(WireReason.Depth);
    }

    [Test]
    public async Task Unpaired_surrogates_are_refused_without_writing_bytes()
    {
        var (highReason, highBytes) = WriteString("\ud800");
        var (lowReason, lowBytes) = WriteString("\udc00");
        var (pairReason, pairBytes) = WriteString("\U0001F600");

        await Assert.That(highReason).IsEqualTo(WireReason.UnpairedSurrogate);
        await Assert.That(highBytes).IsEqualTo(0);
        await Assert.That(lowReason).IsEqualTo(WireReason.UnpairedSurrogate);
        await Assert.That(lowBytes).IsEqualTo(0);
        await Assert.That(pairReason).IsEqualTo(WireReason.None);
        await Assert.That(pairBytes).IsEqualTo(6);
        await Assert.That(WireLimits.TryMeasureUtf8("abc", out var asciiLen)).IsTrue();
        await Assert.That(asciiLen).IsEqualTo(3);
        await Assert.That(WireLimits.TryMeasureUtf8("\U0001F600", out var pairLen)).IsTrue();
        await Assert.That(pairLen).IsEqualTo(4);
        await Assert.That(WireLimits.TryMeasureUtf8("\ud800", out _)).IsFalse();
        await Assert.That(WireLimits.TryMeasureUtf8("\udc00", out _)).IsFalse();
    }

    [Test]
    [Arguments("\"abc\" ", WireReason.Syntax)]
    [Arguments("\"abc\"\"def\"", WireReason.Syntax)]
    [Arguments("\"abc", WireReason.UnderRead)]
    [Arguments("\"abc\\\"", WireReason.UnderRead)]
    [Arguments("\"abc\\u12", WireReason.UnderRead)]
    [Arguments("\"abc\\x\"", WireReason.Syntax)]
    [Arguments("\"a\\/b\"", WireReason.NonCanonicalText)]
    [Arguments("\"\\u0061\"", WireReason.NonCanonicalText)]
    [Arguments("\"\\u000a\"", WireReason.NonCanonicalText)]
    [Arguments("\"\\u0001\"", WireReason.None)]
    public async Task String_reader_enforces_canonical_json_and_finish(
        string json,
        WireReason expected
    )
    {
        await Assert.That(ReadStringAndFinish(Encoding.UTF8.GetBytes(json))).IsEqualTo(expected);
    }

    [Test]
    public async Task String_reader_rejects_invalid_utf8_and_raw_control_bytes()
    {
        byte[] invalidUtf8 = [(byte)'"', (byte)'a', 0xff, (byte)'"'];
        byte[] rawControl = [(byte)'"', (byte)'a', 0x01, (byte)'"'];

        await Assert.That(ReadStringAndFinish(invalidUtf8)).IsEqualTo(WireReason.InvalidUtf8);
        await Assert.That(ReadStringAndFinish(rawControl)).IsEqualTo(WireReason.Syntax);
    }

    [Test]
    public async Task Uri_and_decimal_tokens_enforce_length_bounds()
    {
        const string PREFIX = "https://example.com/";
        var exactUri = PREFIX + new string('a', WireUri.MAX_BYTES - PREFIX.Length);
        var tooLongUri = exactUri + "a";
        var tooLongDecimal = new string('1', JsonNumbers.DECIMAL128_MAX_LENGTH + 1);

        await Assert
            .That(WireUri.Parse(Encoding.ASCII.GetBytes(exactUri), out _))
            .IsEqualTo(WireReason.None);
        await Assert
            .That(WireUri.Parse(Encoding.ASCII.GetBytes(tooLongUri), out _))
            .IsEqualTo(WireReason.TooLong);
        await Assert
            .That(JsonNumbers.ParseDecimal128(Encoding.ASCII.GetBytes(tooLongDecimal), out _))
            .IsEqualTo(WireReason.TooLong);
    }

    private static byte[] BuildNestedArrays(int depth)
    {
        var bytes = new byte[depth * 2];
        bytes.AsSpan(0, depth).Fill((byte)'[');
        bytes.AsSpan(depth, depth).Fill((byte)']');
        return bytes;
    }

    private static byte[] BuildNestedObjects(int depth)
    {
        var builder = new StringBuilder(depth * 10);
        for (var i = 0; i < depth; i++)
        {
            builder.Append("{\"next\":");
        }

        builder.Append('0');
        builder.Append('}', depth);
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static WireReason ReadNestedArrays(byte[] input)
    {
        var reader = new JsonReader(input);
        var opened = 0;
        while (true)
        {
            var reason = reader.ReadArrayStart(out var hasItems);
            if (reason != WireReason.None)
            {
                return reason;
            }

            if (!hasItems)
            {
                break;
            }

            opened++;
        }

        for (var i = 0; i < opened; i++)
        {
            var reason = reader.ReadArrayNext(out var hasMore);
            if (reason != WireReason.None)
            {
                return reason;
            }

            if (hasMore)
            {
                return WireReason.Syntax;
            }
        }

        return reader.Finish();
    }

    private static WireReason ReadNestedObjects(byte[] input, ObjectShape shape)
    {
        var reader = new JsonReader(input);
        var opened = 0;
        for (var i = 0; i < input.Length; i++)
        {
            var reason = reader.ReadObjectBegin();
            if (reason != WireReason.None)
            {
                return reason;
            }

            reason = reader.ReadMemberName(shape, 0);
            if (reason != WireReason.None)
            {
                return reason;
            }

            opened++;
            if (reader.ReadInt32(out _) == WireReason.None)
            {
                break;
            }
        }

        for (var i = 0; i < opened; i++)
        {
            var reason = reader.ReadObjectEnd(shape);
            if (reason != WireReason.None)
            {
                return reason;
            }
        }

        return reader.Finish();
    }

    private static WireReason ReadJsonTree(byte[] input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadJsonValue(out _);
        return reason == WireReason.None ? reader.Finish() : reason;
    }

    private static WireReason WriteNestedArrays(int depth)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        for (var i = 0; i < depth; i++)
        {
            var reason = writer.WriteArrayStart();
            if (reason != WireReason.None)
            {
                return reason;
            }
        }

        for (var i = 0; i < depth; i++)
        {
            writer.WriteArrayEnd();
        }

        return WireReason.None;
    }

    private static WireReason WriteNestedObjects(int depth)
    {
        var shape = new ObjectShape("next");
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        for (var i = 0; i < depth; i++)
        {
            var reason = writer.WriteObjectStart();
            if (reason != WireReason.None)
            {
                return reason;
            }

            if (i + 1 < depth)
            {
                writer.WriteMemberName(shape, 0);
            }
        }

        for (var i = 0; i < depth; i++)
        {
            writer.WriteObjectEnd();
        }

        return WireReason.None;
    }

    private static (WireReason Reason, int BytesWritten) WriteString(string value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var reason = writer.WriteString(value);
        return (reason, buffer.WrittenCount);
    }

    private static WireReason ReadStringAndFinish(byte[] input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadString(out _);
        return reason == WireReason.None ? reader.Finish() : reason;
    }
}
