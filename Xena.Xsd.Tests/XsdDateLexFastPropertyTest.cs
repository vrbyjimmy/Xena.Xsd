// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Value;

namespace Xena.Xsd.Tests;

/// <summary>
/// Differential properties of the xs:date and xs:dateTime fast path (XsdLexScan.getDateLexFast):
/// every value it decides gets the verdict of the cast it replaces, and
/// XsdSimpleTypeValidator.checkPrimitiveLexical gives every value the verdict of the cast plus
/// the XSD 1.0 rule against year 0000. The values are generated around the edges: months 0 and 13,
/// days 0 and 29 to 32 in every month, leap years (0000, 1900, 2000, 2024, 2100), 24:00:00 with and
/// without fraction, minutes and seconds 59 and 60, timezones up to and beyond 14:00.
/// </summary>
[TestClass]
public sealed class XsdDateLexFastPropertyTest
{
    private static readonly string[] Years = { "0000",
        "0001",
        "0004",
        "0100",
        "0400",
        "1900",
        "1972",
        "2000",
        "2023",
        "2024",
        "2100",
        "9999" };
    private static readonly string[] Hours = { "00", "01", "12", "23", "24", "25", "99" };
    private static readonly string[] Minutes = { "00", "01", "59", "60", "99" };
    private static readonly string[] Seconds = { "00", "30", "59", "60", "99" };
    private static readonly string[] Fractions = { "", "", ".0", ".000", ".5", ".05", ".999999999999", "." };
    private static readonly string[] Timezones = { "",
        "",
        "Z",
        "+00:00",
        "-00:00",
        "+14:00",
        "-14:00",
        "+14:01",
        "-14:01",
        "+13:59",
        "-05:60",
        "+15:00",
        "+99:99",
        "z",
        "+1:00",
        "+01:0",
        "+0100",
        " " };
    /// <summary>Shapes left to the general path, and broken ones.</summary>
    private static readonly string[] OtherForms = { "",
        "2024",
        "2024-04-1",
        " 2024-04-16",
        "-2024-04-16",
        "-0000-01-01",
        "02024-04-16",
        "12024-04-16",
        "2024/04/16",
        "2024-04-16T",
        "2024-04-16T09:30",
        "2024-04-16t09:30:00",
        "2024-04-16T09.30.00",
        "2024-0a-16",
        "20a4-04-16",
        "2024-04-16T09:30:00.5.5" };
    private const string Noise = "0129-T:Z+. ";

    private static string Pad2(int? value)
    {
        return JavaExtensions.GetLeadingZero(value!.Value, 2);
    }

    private static bool IsValidByCast(AtomicType prim, string s)
    {
        return XsdValueCompare.CastOrNull(s, prim) != null;
    }

    private static bool IsValidLexical(AtomicType prim, string s, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.CheckPrimitiveLexical(prim, s, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    /// <summary>
    /// The differential check of one value against the general path, for xs:date and xs:dateTime under
    /// both versions.
    /// </summary>
    private static bool CheckValue(string s)
    {
        bool decided = false;
        foreach (var prim in new AtomicType[] { AtomicType.Date, AtomicType.DateTime })
        {
            bool cast = IsValidByCast(prim, s);
            ETriState fast = XsdLexScan.GetDateLexFast(prim, s);
            if (fast.IsKnown)
            {
                decided = true;
                Assert.AreEqual((cast), (fast.IsTrue), prim + " '" + s + "'");
            }
            // The whole lexical check: the cast, and in 1.0 no year 0000
            bool yearZero = s.StartsWith("0000", StringComparison.Ordinal) || s.StartsWith("-0000", StringComparison.Ordinal);
            Assert.AreEqual((cast), (IsValidLexical(prim, s, XsdVersion.V11)), prim + " '" + s + "' 1.1");
            Assert.AreEqual((cast && !yearZero), (IsValidLexical(prim, s, XsdVersion.V10)), prim + " '" + s + "' 1.0");
        }
        return decided;
    }

    /// <summary>
    /// Dates and date-times built from edge values of every field: the fast path decides each form it
    /// covers as the cast does, and covers the plain forms.
    /// </summary>
    [TestMethod]
    public void TestEdgeValuesMatchCast()
    {
        Generator<string> dates = Generators.Of(Years)
                                                                                                  .FlatMap(year => Generators.Ints(0, 13)
                                                                                                                                                            .FlatMap(month => Generators.Ints(0, 32)
                                                                                                                                                                                                                        .Map(day => year +
                                                                                                                                                                                                                            "-" +
                                                                                                                                                                                                                            Pad2(month) +
                                                                                                                                                                                                                            "-" +
                                                                                                                                                                                                                            Pad2(day))));
        Generator<string> times = Generators.Of(Hours)
                                                                                                  .FlatMap(hour => Generators.Of(Minutes)
                                                                                                                                                            .FlatMap(minute => Generators.Of(Seconds)
                                                                                                                                                                                                                          .FlatMap(second => Generators.Of(Fractions)
                                                                                                                                                                                                                                                                                        .Map(fraction => "T" +
                                                                                                                                                                                                                                                                                            hour +
                                                                                                                                                                                                                                                                                            ":" +
                                                                                                                                                                                                                                                                                            minute +
                                                                                                                                                                                                                                                                                            ":" +
                                                                                                                                                                                                                                                                                            second +
                                                                                                                                                                                                                                                                                            fraction))));
        AtomicInteger decided = new AtomicInteger();
        new PropertyChecker().SetTries(20000)
                                                    .ForAll(dates, times, Generators.Of(Timezones), Generators.Booleans(), (date, time, timezone, withTime) => {
                                                                          string s = date + (withTime ? time : "") + timezone;
                                                                          if (CheckValue(s))
                                                                              decided.IncrementAndGet();
                                                                      });
        Assert.IsTrue(decided.Get() > 10000, "the fast path decided too few values: " + decided.Get());
    }

    /// <summary>Every month and day of a leap year, a common year and year 0000, as dates and at 24:00:00.</summary>
    [TestMethod]
    public void TestEveryDay()
    {
        foreach (var year in new string[] { "0000", "1900", "2000", "2023", "2024" })
            for (int month = 0; month <= 13; month++)
                for (int day = 0; day <= 32; day++)
                {
                    string date = year + "-" + Pad2((month)) + "-" + Pad2((day));
                    foreach (var s in new string[] { date, date + "Z", date + "-14:00", date + "T24:00:00", date + "T24:00:01", date + "T24:00:00.000+14:00", date + "T23:59:59.9-14:01" })
                        Assert.IsTrue(CheckValue(s), s);
                }
    }

    /// <summary>Forms the fast path leaves to the general path, and random strings of date characters.</summary>
    [TestMethod]
    public void TestOtherFormsMatchCast()
    {
        foreach (var s in OtherForms)
        {
            CheckValue(s);
            CheckValue(s + "Z");
        }
        new PropertyChecker().SetTries(5000).ForAll(Generators.Strings(Noise, 0, 26), s => {
            CheckValue(s);
            // The same characters after a plain date, so that the time part is mostly what varies
            CheckValue("2024-02-29" + s);
        });
    }
}
