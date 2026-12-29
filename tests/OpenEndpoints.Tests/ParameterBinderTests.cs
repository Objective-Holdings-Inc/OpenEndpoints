// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using OpenEndpoints.Runtime;
using OpenTransport.Serialization;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

/// <summary>
/// The generated binders read a route, query or header value in the one text its kind has on the
/// wire, the form the document gives it: no culture, no spaces, no separators, no second spelling.
/// </summary>
public sealed class ParameterBinderTests
{
    private enum Tone : sbyte
    {
        Low = -1,
        Mid = 0,
        High = 4,
    }

    [Test]
    [Arguments("1.5", true)]
    [Arguments("1.50", true)]
    [Arguments("-2", true)]
    [Arguments("1E-28", true)]
    [Arguments("79228162514264337593543950335", true)]
    [Arguments("1,000", false)]
    [Arguments(" 1.5 ", false)]
    [Arguments("1.5 ", false)]
    [Arguments("+1.5", false)]
    [Arguments("1e+3", false)]
    [Arguments("1E+3", false)]
    [Arguments("79228162514264337593543950336", false)]
    [Arguments("1E-29", false)]
    [Arguments("NaN", false)]
    public async Task Decimal_is_the_decimal128_text_within_System_Decimal(string text, bool read)
    {
        await Assert.That(GeneratedHandlers.TryDecimal(text, out _)).IsEqualTo(read);
    }

    [Test]
    public async Task Decimal_keeps_the_scale_of_its_text()
    {
        _ = GeneratedHandlers.TryDecimal("1.50", out var twoPlaces);
        _ = GeneratedHandlers.TryDecimal("1.5", out var onePlace);

        await Assert.That(twoPlaces.Scale).IsEqualTo((byte)2);
        await Assert.That(onePlace.Scale).IsEqualTo((byte)1);
    }

    [Test]
    [Arguments("1", true)]
    [Arguments("-12", true)]
    [Arguments("+1", false)]
    [Arguments("01", false)]
    [Arguments(" 1", false)]
    [Arguments("1 000", false)]
    [Arguments("1.0", false)]
    [Arguments("2147483648", false)]
    public async Task Int32_is_its_one_integer_text(string text, bool read)
    {
        await Assert
            .That(GeneratedHandlers.TryWire<int>(text, JsonNumbers.ParseInt32, out _))
            .IsEqualTo(read);
    }

    [Test]
    [Arguments("2026-12-06", true)]
    [Arguments("2026-12-6", false)]
    [Arguments("12/06/2026", false)]
    [Arguments(" 2026-12-06", false)]
    public async Task DateOnly_is_the_date_text(string text, bool read)
    {
        await Assert
            .That(GeneratedHandlers.TryWire<DateOnly>(text, WireTimes.ParseDate, out _))
            .IsEqualTo(read);
    }

    [Test]
    [Arguments("2026-12-06 10:00:00", false)]
    [Arguments("12/06/2026 10:00", false)]
    [Arguments("2026-12-06", false)]
    public async Task DateTimeOffset_refuses_other_spellings(string text, bool read)
    {
        await Assert
            .That(GeneratedHandlers.TryWire<DateTimeOffset>(text, WireTimes.ParseDateTime, out _))
            .IsEqualTo(read);
    }

    [Test]
    public async Task DateTimeOffset_reads_the_text_its_writer_writes()
    {
        var value = new DateTimeOffset(2026, 12, 6, 10, 30, 0, TimeSpan.FromHours(-5));
        var buffer = new byte[WireTimes.DateTimeMaxLength];
        _ = WireTimes.FormatDateTime(value, buffer, out var written);
        var text = System.Text.Encoding.UTF8.GetString(buffer, 0, written);

        await Assert
            .That(
                GeneratedHandlers.TryWire<DateTimeOffset>(
                    text,
                    WireTimes.ParseDateTime,
                    out var read
                )
            )
            .IsTrue();
        await Assert.That(read).IsEqualTo(value);
    }

    [Test]
    [Arguments("true", true)]
    [Arguments("false", true)]
    [Arguments("True", false)]
    [Arguments("1", false)]
    [Arguments(" true", false)]
    public async Task Boolean_is_true_or_false(string text, bool read)
    {
        await Assert.That(GeneratedHandlers.TryBoolean(text, out _)).IsEqualTo(read);
    }

    [Test]
    [Arguments("-1", true)]
    [Arguments("0", true)]
    [Arguments("4", true)]
    [Arguments("High", false)]
    [Arguments("+4", false)]
    [Arguments("04", false)]
    [Arguments("2", false)]
    public async Task An_integer_enum_is_one_of_its_member_values(string text, bool read)
    {
        await Assert
            .That(
                GeneratedHandlers.TryEnumValue<Tone>(
                    text,
                    ["-1", "0", "4"],
                    [Tone.Low, Tone.Mid, Tone.High],
                    out _
                )
            )
            .IsEqualTo(read);
    }
}
