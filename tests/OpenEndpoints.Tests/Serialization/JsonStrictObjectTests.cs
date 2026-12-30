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
/// Strict JSON object reading and writing via <see cref="ObjectShape"/>, <see cref="JsonReader"/>,
/// and <see cref="JsonWriter"/>: member order, duplicate/unknown/missing keys, escaped names,
/// optional null handling, and exact round-trip text.
/// </summary>
public sealed class JsonStrictObjectTests
{
    private const string SAMPLE_JSON = """{"alpha":7,"beta":"x","delta":"g","gamma":true}""";

    [Test]
    public async Task Object_shape_rejects_invalid_and_duplicate_wire_names()
    {
        await Assert.That(() => new ObjectShape("")).Throws<ArgumentException>();
        await Assert.That(() => new ObjectShape("Alpha")).Throws<ArgumentException>();
        await Assert.That(() => new ObjectShape("1a")).Throws<ArgumentException>();
        await Assert.That(() => new ObjectShape("a_b")).Throws<ArgumentException>();
        await Assert.That(() => new ObjectShape("alpha", "alpha")).Throws<ArgumentException>();
    }

    [Test]
    public async Task Object_round_trips_all_members_and_preserves_null_values()
    {
        var shape = SampleShape();
        var written = WriteSample(shape, 7, "x", "g", true);
        await Assert.That(written).IsEqualTo(SAMPLE_JSON);

        var (reason, value) = ReadSample(shape, Encoding.UTF8.GetBytes(written));
        await Assert.That(reason).IsEqualTo(WireReason.None);
        (int, string?, string, bool) expected = (7, "x", "g", true);
        await Assert.That(value).IsEqualTo(expected);

        var withNull = WriteSample(shape, 0, null, string.Empty, false);
        await Assert
            .That(withNull)
            .IsEqualTo("""{"alpha":0,"beta":null,"delta":"","gamma":false}""");

        var (nullReason, nullValue) = ReadSample(shape, Encoding.UTF8.GetBytes(withNull));
        await Assert.That(nullReason).IsEqualTo(WireReason.None);
        await Assert.That(nullValue).IsEqualTo((0, (string?)null, string.Empty, false));
    }

    [Test]
    public async Task Empty_object_round_trips_and_rejects_extra_members()
    {
        var empty = new ObjectShape();
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var openReason = writer.WriteObjectStart();
        writer.WriteObjectEnd();

        await Assert.That(openReason).IsEqualTo(WireReason.None);
        await Assert.That(Encoding.UTF8.GetString(buffer.WrittenSpan)).IsEqualTo("{}");
        await Assert.That(ReadEmptyObject(empty, "{}"u8)).IsEqualTo(WireReason.None);
        await Assert
            .That(ReadEmptyObject(empty, """{"a":1}"""u8))
            .IsEqualTo(WireReason.UnknownMember);
        await Assert.That(ReadEmptyObject(empty, "{,}"u8)).IsEqualTo(WireReason.Syntax);
    }

    [Test]
    [Arguments(
        """{"alpha":7,"beta":"x","delta":"g","gamma":true,"zeta":0}""",
        WireReason.UnknownMember
    )]
    [Arguments("""{"Alpha":7,"beta":"x","delta":"g","gamma":true}""", WireReason.UnknownMember)]
    [Arguments(
        """{"alpha":7,"beta":"x","delta":"g","gamma":true,"alpha":0}""",
        WireReason.DuplicateKey
    )]
    [Arguments(
        """{"alpha":7,"alpha":7,"beta":"x","delta":"g","gamma":true}""",
        WireReason.DuplicateKey
    )]
    [Arguments("""{"gamma":true,"delta":"g","beta":"x","alpha":7}""", WireReason.MemberOrder)]
    [Arguments("""{"alpha":7,"gamma":true}""", WireReason.MemberOrder)]
    [Arguments("""{"alpha":7,"beta":"x","delta":"g"}""", WireReason.MissingMember)]
    [Arguments("{}", WireReason.MissingMember)]
    [Arguments("""{"\u0061lpha":7}""", WireReason.EscapedName)]
    [Arguments("""{"alp\/ha":7}""", WireReason.EscapedName)]
    [Arguments("""{"alpha":"x","zeta":1}""", WireReason.WrongType)]
    [Arguments("""{"zeta":1,"alpha":"x"}""", WireReason.UnknownMember)]
    [Arguments("""{"alpha":null,"beta":"x","delta":"g","gamma":true}""", WireReason.NullNotAllowed)]
    [Arguments("""{"alpha":7,"beta":"x","delta":null,"gamma":true}""", WireReason.NullNotAllowed)]
    [Arguments("""{"alpha":"7","beta":"x","delta":"g","gamma":true}""", WireReason.WrongType)]
    [Arguments("""{"alpha":7,"beta":"x","delta":"g","gamma":true} """, WireReason.Syntax)]
    [Arguments("""{"alpha":7,"beta":"x","delta":"g","gamma":true}{}""", WireReason.Syntax)]
    [Arguments("[]", WireReason.WrongType)]
    [Arguments("null", WireReason.NullNotAllowed)]
    [Arguments("", WireReason.UnderRead)]
    [Arguments("""{"alpha":7""", WireReason.UnderRead)]
    public async Task Strict_object_reader_reports_first_fault(string json, WireReason expected)
    {
        var (reason, _) = ReadSample(SampleShape(), Encoding.UTF8.GetBytes(json));
        await Assert.That(reason).IsEqualTo(expected);
    }

    [Test]
    public async Task Strict_object_reader_rejects_invalid_utf8_and_control_bytes_in_names()
    {
        var shape = SampleShape();
        byte[] invalidUtf8 =
        [
            (byte)'{',
            (byte)'"',
            (byte)'a',
            0xff,
            (byte)'"',
            (byte)':',
            (byte)'1',
            (byte)'}',
        ];
        var (utf8Reason, _) = ReadSample(shape, invalidUtf8);
        var (controlReason, _) = ReadSample(shape, "{\"alp\u0001ha\":7}"u8);

        await Assert.That(utf8Reason).IsEqualTo(WireReason.InvalidUtf8);
        await Assert.That(controlReason).IsEqualTo(WireReason.Syntax);
    }

    private static ObjectShape SampleShape() => new("alpha", "beta", "delta", "gamma");

    private static string WriteSample(
        ObjectShape shape,
        int alpha,
        string? beta,
        string delta,
        bool gamma
    )
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        _ = writer.WriteObjectStart();
        writer.WriteMemberName(shape, 0);
        writer.WriteInt32(alpha);
        writer.WriteMemberName(shape, 1);
        if (beta is null)
        {
            writer.WriteNull();
        }
        else
        {
            _ = writer.WriteString(beta);
        }

        writer.WriteMemberName(shape, 2);
        _ = writer.WriteString(delta);
        writer.WriteMemberName(shape, 3);
        writer.WriteBoolean(gamma);
        writer.WriteObjectEnd();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static (WireReason Reason, (int, string?, string, bool) Value) ReadSample(
        ObjectShape shape,
        ReadOnlySpan<byte> input
    )
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadObjectBegin();
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadMemberName(shape, 0);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadInt32(out var alpha);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadMemberName(shape, 1);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadNullable(out var betaIsNull);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        string? beta = null;
        if (!betaIsNull)
        {
            reason = reader.ReadString(out var betaWire);
            if (reason != WireReason.None)
            {
                return (reason, default);
            }

            beta = betaWire.ToString();
        }

        reason = reader.ReadMemberName(shape, 2);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadString(out var deltaWire);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadMemberName(shape, 3);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadBoolean(out var gamma);
        if (reason != WireReason.None)
        {
            return (reason, default);
        }

        reason = reader.ReadObjectEnd(shape);
        if (reason == WireReason.None)
        {
            reason = reader.Finish();
        }

        return reason == WireReason.None
            ? (WireReason.None, (alpha, beta, deltaWire.ToString(), gamma))
            : (reason, default);
    }

    private static WireReason ReadEmptyObject(ObjectShape shape, ReadOnlySpan<byte> input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadObjectBegin();
        if (reason == WireReason.None)
        {
            reason = reader.ReadObjectEnd(shape);
        }

        if (reason == WireReason.None)
        {
            reason = reader.Finish();
        }

        return reason;
    }
}
