// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Buffers;
using System.Numerics;
using System.Text;
using OpenEndpoints.Serialization;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests.Serialization;

/// <summary>
/// Strict JSON scalar codecs: <see cref="WireUri"/>, <see cref="OtDecimal"/> /
/// <see cref="Decimal128"/>, <see cref="WireTimes"/>, <see cref="WireUuid"/>, and
/// <see cref="WireDuration"/>.
/// </summary>
public sealed class JsonScalarCodecTests
{
    [Test]
    [Arguments("https://example.com/a/b?c=1#d")]
    [Arguments("http://127.0.0.1:8080/x")]
    [Arguments("https://[::1]:443/v1")]
    public async Task Uri_round_trips_original_string_unchanged(string text)
    {
        var uri = new Uri(text, UriKind.Absolute);
        var (writeReason, json) = WriteUri(uri);
        var (readReason, roundTripped) = ReadUri(Encoding.UTF8.GetBytes(json));

        await Assert.That(writeReason).IsEqualTo(WireReason.None);
        await Assert.That(json).IsEqualTo($"\"{text}\"");
        await Assert.That(readReason).IsEqualTo(WireReason.None);
        await Assert.That(roundTripped?.OriginalString).IsEqualTo(text);
    }

    [Test]
    [Arguments("/relative/path")]
    [Arguments("https:///no-host")]
    [Arguments("https://example.com/a b")]
    [Arguments("https://example.com/\u0001")]
    [Arguments("https://example.com/caf\u00e9")]
    [Arguments("a://example.com")]
    public async Task Uri_rejects_invalid_and_non_canonical_texts(string text)
    {
        var (encodeReason, _) = EncodeUri(text);
        var parseReason = WireUri.Parse(Encoding.UTF8.GetBytes(text), out _);

        await Assert.That(encodeReason).IsEqualTo(WireReason.NonCanonicalText);
        await Assert.That(parseReason).IsEqualTo(WireReason.NonCanonicalText);
    }

    [Test]
    public async Task Uri_rejects_relative_instance_and_unpaired_surrogate()
    {
        var relative = new Uri("/relative/path", UriKind.Relative);
        var (writeReason, json) = WriteUri(relative);
        var (surrogateReason, _) = EncodeUri("\ud800");
        var (rawCtrlReason, _) = ReadUri(Encoding.UTF8.GetBytes("\"https://example.com/\u0001\""));
        var (escCtrlReason, _) = ReadUri("\"https://example.com/\\u0001\""u8);

        await Assert.That(writeReason).IsEqualTo(WireReason.NonCanonicalText);
        await Assert.That(json).IsEqualTo(string.Empty);
        await Assert.That(surrogateReason).IsEqualTo(WireReason.UnpairedSurrogate);
        await Assert.That(rawCtrlReason).IsEqualTo(WireReason.Syntax);
        await Assert.That(escCtrlReason).IsEqualTo(WireReason.NonCanonicalText);
    }

    [Test]
    public async Task Decimal128_round_trips_1e_minus_28_and_preserves_scale()
    {
        var parseTiny = JsonNumbers.ParseDecimal128("1E-28"u8, out var tiny128);
        var toTiny = OtDecimal.ToSystemDecimal(tiny128, out var tiny);
        var formattedTiny = FormatDecimal128(tiny128);

        await Assert.That(parseTiny).IsEqualTo(WireReason.None);
        await Assert.That(toTiny).IsEqualTo(WireReason.None);
        await Assert.That(tiny).IsEqualTo(1e-28m);
        await Assert.That(tiny.Scale).IsEqualTo((byte)28);
        await Assert.That(formattedTiny).IsEqualTo("1E-28");

        var (writeReason, json) = WriteSystemDecimal(1.50m);
        var (readReason, readValue) = ReadSystemDecimal(Encoding.ASCII.GetBytes(json));
        await Assert.That(writeReason).IsEqualTo(WireReason.None);
        await Assert.That(json).IsEqualTo("1.50");
        await Assert.That(readReason).IsEqualTo(WireReason.None);
        await Assert.That(readValue.Scale).IsEqualTo((byte)2);

        var max128 = OtDecimal.FromSystemDecimal(decimal.MaxValue);
        var maxText = FormatDecimal128(max128);
        await Assert.That(maxText).IsEqualTo("79228162514264337593543950335");
        await Assert
            .That(OtDecimal.ToSystemDecimal(max128, out var backMax))
            .IsEqualTo(WireReason.None);
        await Assert.That(backMax).IsEqualTo(decimal.MaxValue);
    }

    [Test]
    public async Task Decimal_and_float_reject_non_finite_negative_zero_and_overflow()
    {
        await Assert
            .That(JsonNumbers.ParseDecimal128("1E-29"u8, out var underScale))
            .IsEqualTo(WireReason.None);
        await Assert.That(OtDecimal.ToSystemDecimal(underScale, out _)).IsEqualTo(WireReason.Range);

        await Assert
            .That(JsonNumbers.ParseDecimal128("79228162514264337593543950336"u8, out var tooBig))
            .IsEqualTo(WireReason.None);
        await Assert.That(OtDecimal.ToSystemDecimal(tooBig, out _)).IsEqualTo(WireReason.Range);

        await Assert
            .That(JsonNumbers.ParseDecimal128("1E-6177"u8, out _))
            .IsEqualTo(WireReason.Range);
        await Assert
            .That(JsonNumbers.ParseDecimal128("-0"u8, out _))
            .IsEqualTo(WireReason.NegativeZero);
        await Assert.That(JsonNumbers.ParseDecimal128("NaN"u8, out _)).IsEqualTo(WireReason.Syntax);
        await Assert
            .That(JsonNumbers.ParseDecimal128("Infinity"u8, out _))
            .IsEqualTo(WireReason.Syntax);
        await Assert
            .That(JsonNumbers.ParseDecimal128("-Infinity"u8, out _))
            .IsEqualTo(WireReason.Syntax);

        var inf128 = Decimal128.DecodeBinary(new UInt128(0x7800_0000_0000_0000UL, 0));
        var nan128 = Decimal128.DecodeBinary(new UInt128(0x7c00_0000_0000_0000UL, 0));
        await Assert.That(FormatDecimal128Reason(inf128)).IsEqualTo(WireReason.NonFinite);
        await Assert.That(FormatDecimal128Reason(nan128)).IsEqualTo(WireReason.NonFinite);
        await Assert.That(FormatBinary64Reason(double.NaN)).IsEqualTo(WireReason.NonFinite);
        await Assert
            .That(FormatBinary64Reason(double.PositiveInfinity))
            .IsEqualTo(WireReason.NonFinite);
        await Assert
            .That(FormatBinary64Reason(double.NegativeInfinity))
            .IsEqualTo(WireReason.NonFinite);
    }

    [Test]
    [Arguments("2026-12-29", WireReason.None)]
    [Arguments("2024-02-29", WireReason.None)]
    [Arguments("2025-02-29", WireReason.NonCanonicalText)]
    [Arguments("2026-12-9", WireReason.NonCanonicalText)]
    [Arguments("2026.12.29", WireReason.NonCanonicalText)]
    public async Task Wire_date_enforces_canonical_format(string text, WireReason expected)
    {
        var got = WireTimes.ParseDate(Encoding.UTF8.GetBytes(text), out var date);
        await Assert.That(got).IsEqualTo(expected);
        if (expected == WireReason.None)
        {
            Span<byte> buf = stackalloc byte[WireTimes.DateLength];
            var len = WireTimes.FormatDate(date, buf);
            await Assert.That(Encoding.ASCII.GetString(buf[..len])).IsEqualTo(text);
        }
    }

    [Test]
    [Arguments("23:59:59.999999", WireReason.None)]
    [Arguments("00:00:00.000000", WireReason.None)]
    [Arguments("23:59:59.99999", WireReason.NonCanonicalText)]
    [Arguments("23:59:59,999999", WireReason.NonCanonicalText)]
    [Arguments("9:30:00.000000", WireReason.NonCanonicalText)]
    public async Task Wire_time_enforces_canonical_format(string text, WireReason expected)
    {
        await Assert
            .That(WireTimes.ParseTime(Encoding.UTF8.GetBytes(text), out _))
            .IsEqualTo(expected);
    }

    [Test]
    [Arguments("2026-11-15T14:30:00.000000Z", WireReason.None)]
    [Arguments("2026-11-15T14:30:00.000000+14:00", WireReason.None)]
    [Arguments("2026-11-15T14:30:00.000000-14:00", WireReason.None)]
    [Arguments("2000-02-29T14:30:00.000000Z", WireReason.None)]
    [Arguments("1900-02-29T14:30:00.000000Z", WireReason.NonCanonicalText)]
    [Arguments("2026-11-15T14:30:00.000000+00:00", WireReason.NonCanonicalText)]
    [Arguments("2026-11-15T14:30:00.000000-00:00", WireReason.NonCanonicalText)]
    [Arguments("2026-11-15T14:30:00.000000+14:01", WireReason.NonCanonicalText)]
    [Arguments("2026-11-15T14:30:00.000000+05:60", WireReason.NonCanonicalText)]
    [Arguments("0001-01-01T00:00:00.000000+00:01", WireReason.Range)]
    [Arguments("9999-12-31T23:59:59.999999-00:01", WireReason.Range)]
    public async Task Wire_datetime_enforces_strict_rfc3339(string text, WireReason expected)
    {
        await Assert
            .That(WireTimes.ParseDateTime(Encoding.UTF8.GetBytes(text), out _))
            .IsEqualTo(expected);
    }

    [Test]
    public async Task Sub_microsecond_times_and_durations_are_refused()
    {
        var time = new TimeOnly(1, 2, 3).Add(TimeSpan.FromTicks(5));
        var instant = new DateTimeOffset(2026, 11, 15, 1, 2, 3, TimeSpan.Zero).AddTicks(5);
        var (timeReason, timeBytes) = WriteTime(time);
        var (dtReason, dtBytes) = WriteDateTime(instant);

        await Assert.That(timeReason).IsEqualTo(WireReason.SubMicrosecond);
        await Assert.That(timeBytes).IsEqualTo(0);
        await Assert.That(dtReason).IsEqualTo(WireReason.SubMicrosecond);
        await Assert.That(dtBytes).IsEqualTo(0);
        await Assert
            .That(WireDuration.TryFromTimeSpan(TimeSpan.FromTicks(15), out _))
            .IsEqualTo(WireReason.SubMicrosecond);
        await Assert
            .That(WireDuration.TryFromTimeSpan(TimeSpan.FromTicks(10), out var one))
            .IsEqualTo(WireReason.None);
        await Assert.That(one).IsEqualTo(1L);
        await Assert
            .That(WireDuration.TryFromNanoseconds(1000, out var nsOne))
            .IsEqualTo(WireReason.None);
        await Assert.That(nsOne).IsEqualTo(1L);
        await Assert
            .That(WireDuration.TryFromNanoseconds(1500, out _))
            .IsEqualTo(WireReason.SubMicrosecond);
        await Assert
            .That(WireDuration.TryFromNanoseconds(((Int128)long.MaxValue * 1000) + 1000, out _))
            .IsEqualTo(WireReason.Range);
        await Assert.That(WireDuration.TryToTimeSpan(42, out var span)).IsEqualTo(WireReason.None);
        await Assert.That(span).IsEqualTo(TimeSpan.FromTicks(420));
        await Assert
            .That(WireDuration.TryToTimeSpan(long.MaxValue, out _))
            .IsEqualTo(WireReason.Range);
    }

    [Test]
    public async Task Wire_uuid_enforces_lowercase_rfc9562_and_byte_order()
    {
        var id = new Guid("01234567-89ab-cdef-0123-456789abcdef");
        var (jsonReason, json) = WriteUuid(id);
        var (readReason, parsed) = ReadUuid(Encoding.ASCII.GetBytes(json));

        await Assert.That(jsonReason).IsEqualTo(WireReason.None);
        await Assert.That(json).IsEqualTo("\"01234567-89ab-cdef-0123-456789abcdef\"");
        await Assert.That(readReason).IsEqualTo(WireReason.None);
        await Assert.That(parsed).IsEqualTo(id);
        await Assert
            .That(WireUuid.Parse("01234567-89AB-CDEF-0123-456789ABCDEF"u8, out _))
            .IsEqualTo(WireReason.NonCanonicalText);
        await Assert
            .That(WireUuid.Parse("{01234567-89ab-cdef-0123-456789abcdef}"u8, out _))
            .IsEqualTo(WireReason.NonCanonicalText);
        await Assert
            .That(WireUuid.Parse("0123456789abcdef0123456789abcdef"u8, out _))
            .IsEqualTo(WireReason.NonCanonicalText);
        await Assert
            .That(WireUuid.Parse("urn:uuid:01234567-89ab-cdef-0123-456789abcdef"u8, out _))
            .IsEqualTo(WireReason.NonCanonicalText);
        await Assert.That(WireUuid.Compare(Guid.Empty, id)).IsLessThan(0);
        await Assert.That(WireUuid.Compare(id, Guid.Empty)).IsGreaterThan(0);
        await Assert.That(WireUuid.Compare(id, id)).IsEqualTo(0);
    }

    private static (WireReason Reason, string Json) WriteUri(Uri value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var reason = writer.WriteUri(value);
        return (reason, Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    private static (WireReason Reason, Uri? Value) ReadUri(ReadOnlySpan<byte> input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadUri(out var value);
        if (reason == WireReason.None)
        {
            reason = reader.Finish();
        }

        return (reason, value);
    }

    private static (WireReason Reason, int Length) EncodeUri(string text)
    {
        Span<byte> stack = stackalloc byte[WireUri.STACK_BYTES];
        var reason = WireUri.Encode(text, stack, out var ascii);
        return (reason, ascii.Length);
    }

    private static string FormatDecimal128(Decimal128 value)
    {
        Span<byte> buffer = stackalloc byte[JsonNumbers.MaxLength];
        _ = JsonNumbers.FormatDecimal128(value, buffer, out var written);
        return Encoding.ASCII.GetString(buffer[..written]);
    }

    private static WireReason FormatDecimal128Reason(Decimal128 value)
    {
        Span<byte> scratch = stackalloc byte[JsonNumbers.DECIMAL128_MAX_LENGTH];
        return JsonNumbers.FormatDecimal128(value, scratch, out _);
    }

    private static WireReason FormatBinary64Reason(double value)
    {
        Span<byte> scratch = stackalloc byte[JsonNumbers.BINARY64_MAX_LENGTH];
        return JsonNumbers.FormatBinary64(value, scratch, out _);
    }

    private static (WireReason Reason, string Json) WriteSystemDecimal(decimal value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var reason = writer.WriteSystemDecimal(value);
        return (reason, Encoding.ASCII.GetString(buffer.WrittenSpan));
    }

    private static (WireReason Reason, decimal Value) ReadSystemDecimal(ReadOnlySpan<byte> input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadSystemDecimal(out var value);
        if (reason == WireReason.None)
        {
            reason = reader.Finish();
        }

        return (reason, value);
    }

    private static (WireReason Reason, int BytesWritten) WriteTime(TimeOnly value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var reason = writer.WriteTime(value);
        return (reason, buffer.WrittenCount);
    }

    private static (WireReason Reason, int BytesWritten) WriteDateTime(DateTimeOffset value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        var reason = writer.WriteDateTime(value);
        return (reason, buffer.WrittenCount);
    }

    private static (WireReason Reason, string Json) WriteUuid(Guid value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new JsonWriter(buffer);
        writer.WriteUuid(value);
        return (WireReason.None, Encoding.ASCII.GetString(buffer.WrittenSpan));
    }

    private static (WireReason Reason, Guid Value) ReadUuid(ReadOnlySpan<byte> input)
    {
        var reader = new JsonReader(input);
        var reason = reader.ReadUuid(out var value);
        if (reason == WireReason.None)
        {
            reason = reader.Finish();
        }

        return (reason, value);
    }
}
