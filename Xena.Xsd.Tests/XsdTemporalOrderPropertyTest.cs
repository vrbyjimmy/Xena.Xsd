// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Numerics;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the bound facets (minInclusive, minExclusive, maxInclusive,
/// maxExclusive) on the date and time types and on xs:duration (XML Schema 1.1 Part 2, sections
/// 3.3.6 to 3.3.13 and 4.3.7 to 4.3.10). The expected order is computed with
/// <code>java.time</code>: values with a timezone are compared on the time line, values without
/// among themselves by their local fields, and a value without timezone against one with a timezone
/// only where all offsets from -14:00 to +14:00 agree (otherwise the two are incomparable, and a
/// bound facet is not satisfied). Durations are ordered by adding them to the four reference
/// dateTimes of the specification; where these disagree the two durations are incomparable.
/// </summary>
[TestClass]
public sealed class XsdTemporalOrderPropertyTest
{
    private static readonly string[] TemporalTypes = { "dateTime", "date", "time", "gYearMonth", "gYear" };
    private static readonly string[] BoundFacets = { "minInclusive", "minExclusive", "maxInclusive", "maxExclusive" };
    private static readonly int[] Years = { 2000, 1999, 2024, 1, 9999, 10000 };
    private static readonly int[] Months = { 1, 2, 12 };
    private static readonly int[] Days = { 1, 2, 28, 31 };
    private static readonly int[] Hours = { 0, 1, 12, 23, 24 };
    private static readonly int[] Minutes = { 0, 30, 59 };
    private static readonly string[] Fractions = { "", ".5", ".50", ".001" };
    /// <summary>Timezone offsets in minutes and their lexical forms; null for no timezone</summary>
    private static readonly int[] Offsets = { 0, 0, 60, -330, 840, -840 };
    private static readonly string[] OffsetLexical = { "Z", "+00:00", "+01:00", "-05:30", "+14:00", "-14:00" };
    /// <summary>The day fields of the generated durations, -1 for none</summary>
    private static readonly int[] DurationDays = { -1, 0, 1, 27, 28, 29, 30, 31 };
    /// <summary>The maximum timezone offset in seconds</summary>
    private const long MaxOffsetSeconds = 14 * 3600;

    /// <summary>The four dateTimes the order of durations is defined with</summary>
    private static readonly LocalDateTime[] DurationReferences = { LocalDateTime.Of(1696, 9, 1, 0, 0),
        LocalDateTime.Of(1697, 2, 1, 0, 0),
        LocalDateTime.Of(1903, 3, 1, 0, 0),
        LocalDateTime.Of(1903, 7, 1, 0, 0) };

    /// <summary>The result of a comparison in a partial order</summary>
    private enum Order
    {
        Less,
            Equal,
            Greater,
            Indeterminate
    }

    /// <summary>A generated value of a date or time type.</summary>
    private sealed record Temporal(string Lexical, long Seconds, BigDecimal Fraction, int? OffsetSeconds)
    {
        public override string ToString()
        {
            return Lexical;
        }
    }

    /// <summary>A date or time type with generated values of it.</summary>
    private sealed record TemporalCase(string Type, List<Temporal> Values)
    {}

    /// <summary>A generated duration.</summary>
    private sealed record Duration(string Lexical, long Months, BigDecimal Seconds)
    {
        public override string ToString()
        {
            return Lexical;
        }
    }

    private static Order FromCompare(int cmp)
    {
        return cmp < 0 ? Order.Less : cmp > 0 ? Order.Greater : Order.Equal;
    }


    private static BigDecimal Instant(Temporal value, long offsetSeconds)
    {
        return BigDecimal.ValueOf(value.Seconds - offsetSeconds).Add(value.Fraction);
    }

    /// <summary>Compare two values of the same date or time type in the partial order of XML Schema.</summary>
    private static Order Compare(Temporal left, Temporal right)
    {
        int? leftOffset = left.OffsetSeconds;
        int? rightOffset = right.OffsetSeconds;
        if (leftOffset != null && rightOffset != null)
            return FromCompare(Instant(left, leftOffset.Value).CompareTo(Instant(right, rightOffset.Value)));
        if (leftOffset == null && rightOffset == null)
            return FromCompare(Instant(left, 0).CompareTo(Instant(right, 0)));
        if (leftOffset == null)
        {
            // The value without timezone stands for any instant between its local time at +14:00 and at -14:00
            if (Instant(left, -MaxOffsetSeconds).CompareTo(Instant(right, rightOffset!.Value)) < 0)
                return Order.Less;
            if (Instant(left, MaxOffsetSeconds).CompareTo(Instant(right, rightOffset.Value)) > 0)
                return Order.Greater;
            return Order.Indeterminate;
        }
        Order reverse = Compare(right, left);
        return (reverse) switch
        {
            Order.Less => Order.Greater,
                Order.Greater => Order.Less,
                _ => reverse,
        };
    }

    private static bool Satisfies(string facet, Order order)
    {
        return (facet) switch
        {
            "minInclusive" => order == Order.Greater || order == Order.Equal,
                "minExclusive" => order == Order.Greater,
                "maxInclusive" => order == Order.Less || order == Order.Equal,
                _ => order == Order.Less,
        };
    }

    private static string Year(int year)
    {
        return JavaExtensions.GetLeadingZero(year, 4);
    }

    private static string Two(int n)
    {
        return JavaExtensions.GetLeadingZero(n, 2);
    }


    private static Generator<Temporal> Temporals(string typeText, int timezoneMode)
    {
        return Generators.Lists(Generators.Ints(0, 63), 9, 9).Map(draws => {
            int year = Years[draws[0] % Years.Length];
            int month = Months[draws[1] % Months.Length];
            int day = Days[draws[2] % Days.Length];
            if (month == 2 && day > 28)
                day = 28;
            int hour = Hours[draws[3] % Hours.Length];
            int minute = Minutes[draws[4] % Minutes.Length];
            int second = draws[5] % 2 == 0 ? 0 : 59;
            string fractionText = Fractions[draws[6] % Fractions.Length];
            if (hour == 24)
            {
                // The end of the day is only allowed with zero minutes and seconds
                minute = 0;
                second = 0;
                fractionText = "";
                if (!typeText.Equals("dateTime"))
                    hour = 23;
            }
            bool timezone = timezoneMode == 1 || (timezoneMode == 2 && draws[7] % 2 == 0);
            int offsetIndex = draws[8] % Offsets.Length;

            StringBuilder lexical = new StringBuilder();
            LocalDateTime local;
            switch (typeText)
            {
                case "dateTime" :
                {
                    lexical.Append(Year(year))
                                    .Append('-')
                                    .Append(Two(month))
                                    .Append('-')
                                    .Append(Two(day))
                                    .Append('T')
                                    .Append(Two(hour))
                                    .Append(':')
                                    .Append(Two(minute))
                                    .Append(':')
                                    .Append(Two(second))
                                    .Append(fractionText);
                    local = hour == 24 ? LocalDateTime.Of(year, month, day, 0, 0).PlusDays(1)
                                                              : LocalDateTime.Of(year, month, day, hour, minute, second);
                }
break;
                case "date" :
                {
                    lexical.Append(Year(year)).Append('-').Append(Two(month)).Append('-').Append(Two(day));
                    local = LocalDateTime.Of(year, month, day, 0, 0);
                    fractionText = "";
                }
break;
                case "time" :
                {
                    lexical.Append(Two(hour))
                                    .Append(':')
                                    .Append(Two(minute))
                                    .Append(':')
                                    .Append(Two(second))
                                    .Append(fractionText);
                    // Any reference date gives the same order
                    local = LocalDateTime.Of(1972, 12, 31, hour, minute, second);
                }
break;
                case "gYearMonth" :
                {
                    lexical.Append(Year(year)).Append('-').Append(Two(month));
                    local = LocalDateTime.Of(year, month, 1, 0, 0);
                    fractionText = "";
                }
break;
                default :
                {
                    lexical.Append(Year(year));
                    local = LocalDateTime.Of(year, 1, 1, 0, 0);
                    fractionText = "";
                }
break;
            }
            int? offset = null;
            if (timezone)
            {
                lexical.Append(OffsetLexical[offsetIndex]);
                offset = (Offsets[offsetIndex] * 60);
            }
            BigDecimal fraction = fractionText.Length == 0 ? BigDecimal.Zero : BigDecimal.Parse("0" + fractionText);
            return new Temporal(lexical.ToString(), local.ToEpochSecond(ZoneOffset.Utc), fraction, offset);
        });
    }

    private static void AssertValid(XsdSimpleType[] types, string message, bool expected, string valueText)
    {
        Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(types[0], valueText, XsdVersion.V10)), message + " (1.0)");
        Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(types[1], valueText, XsdVersion.V11)), message + " (1.1)");
    }

    private static XsdSimpleType[]? Compile(string @base, string facets)
    {
        XsdSimpleType? type10 = XsdPropertyTestHelper.CompileRestriction(@base, facets, XsdVersion.V10);
        XsdSimpleType? type11 = XsdPropertyTestHelper.CompileRestriction(@base, facets, XsdVersion.V11);
        Assert.AreEqual((type10 != null), (type11 != null), facets + " (1.0 vs 1.1)");
        return type10 == null ? null : new XsdSimpleType[] { type10, type11! };
    }


    private static Generator<TemporalCase> Cases(int count)
    {
        return Generators.Ints(0, TemporalTypes.Length - 1)
                                          .FlatMap(type => Generators.Ints(0, 2)
                                                                                                    .FlatMap(mode => Generators.Lists(Temporals(TemporalTypes[type], mode), count, count)
                                                                                                                                                              .Map(values => new TemporalCase(TemporalTypes[type], values))));
    }

    /// <summary>
    /// Model property: a restriction of a date or time type with one bound facet accepts a value
    /// exactly when it stands in the required relation to the bound in the partial order, with and
    /// without timezones, also mixed.
    /// </summary>
    [TestMethod]
    public void TestSingleBound()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Cases(7), Generators.Ints(0, BoundFacets.Length - 1), (@case, facet) => {
                                                        string typeText = @case.Type;
                                                        string facetText = BoundFacets[facet];
                                                        Temporal bound = @case.Values[0];
                                                        string facets = "<xs:" + facetText + " value=\"" + bound.Lexical + "\"/>";
                                                        XsdSimpleType[]? types = Compile(typeText, facets);
                                                        Assert.IsNotNull(types, typeText + " " + facets);
                                                        foreach (var value in @case.Values)
                                                        {
                                                            Order order = Compare(value, bound);
                                                            AssertValid(types, typeText + " " + facets + " " + value + " (" + order + ")", Satisfies(facetText, order), value.Lexical);
                                                        }
                                                    });
    }

    /// <summary>
    /// Model property: with a lower and an upper bound the restriction is a schema error when the
    /// lower bound is greater than the upper one, valid when it is less, and accepts a value exactly
    /// when both bounds are satisfied.
    /// </summary>
    [TestMethod]
    public void TestTwoBounds()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Cases(8), Generators.Booleans(), Generators.Booleans(), (@case, minInclusive, maxInclusive) => {
                                                        string typeText = @case.Type;
                                                        string min = minInclusive ? "minInclusive" : "minExclusive";
                                                        string max = maxInclusive ? "maxInclusive" : "maxExclusive";
                                                        Temporal low = @case.Values[0];
                                                        Temporal high = @case.Values[1];
                                                        string facets = "<xs:" +
                                                            min +
                                                            " value=\"" +
                                                            low.Lexical +
                                                            "\"/><xs:" +
                                                            max +
                                                            " value=\"" +
                                                            high.Lexical +
                                                            "\"/>";
                                                        XsdSimpleType[]? types = Compile(typeText, facets);
                                                        Order bounds = Compare(low, high);
                                                        if (bounds == Order.Less)
                                                            Assert.IsNotNull(types, typeText + " " + facets + " must compile");
                                                        if (bounds == Order.Greater)
                                                            Assert.IsNull(types, typeText + " " + facets + " must not compile");
                                                        if (types != null)
                                                            foreach (var value in @case.Values)
                                                            {
                                                                Order lowType = Compare(value, low);
                                                                Order highType = Compare(value, high);
                                                                AssertValid(types, typeText + " " + facets + " " + value + " (" + lowType + ", " + highType + ")", Satisfies(min, lowType) && Satisfies(max, highType), value.Lexical);
                                                            }
                                                    });
    }


    private static Generator<Duration> Durations()
    {
        return Generators.Lists(Generators.Ints(0, 40), 7, 7).Map(draws => {
            bool negative = draws[0] % 3 == 2;
            // Each field is absent (-1) or has a small value
            int years = draws[1] % 4 - 2;
            int months = draws[2] % 5 - 2;
            // Day counts around the month lengths make incomparable pairs likely
            int days = DurationDays[draws[3] % DurationDays.Length];
            int hours = draws[4] % 30 - 2;
            int minutes = draws[5] % 4 - 2;
            int secondsDraw = draws[6] % 5 - 1;
            string? seconds = secondsDraw < 0 ? null : new string[] { "0", "1.5", "59", "3600" }[secondsDraw];

            StringBuilder sb = new StringBuilder();
            if (negative)
                sb.Append('-');
            sb.Append('P');
            long totalMonths = 0;
            BigDecimal totalSeconds = BigDecimal.Zero;
            if (years >= 0)
            {
                sb.Append(years).Append('Y');
                totalMonths += 12L * years;
            }
            if (months >= 0)
            {
                sb.Append(months).Append('M');
                totalMonths += months;
            }
            if (days >= 0)
            {
                sb.Append(days).Append('D');
                totalSeconds = totalSeconds.Add(BigDecimal.ValueOf(86400L * days));
            }
            if (hours >= 0 || minutes >= 0 || seconds != null)
            {
                sb.Append('T');
                if (hours >= 0)
                {
                    sb.Append(hours).Append('H');
                    totalSeconds = totalSeconds.Add(BigDecimal.ValueOf(3600L * hours));
                }
                if (minutes >= 0)
                {
                    sb.Append(minutes).Append('M');
                    totalSeconds = totalSeconds.Add(BigDecimal.ValueOf(60L * minutes));
                }
                if (seconds != null)
                {
                    sb.Append(seconds).Append('S');
                    totalSeconds = totalSeconds.Add(BigDecimal.Parse(seconds));
                }
            }
            else
                if (years < 0 && months < 0 && days < 0)
                {
                    // At least one field is needed
                    sb.Append("0D");
                }
            if (negative)
                return new Duration(sb.ToString(), -totalMonths, totalSeconds.Negate());
            return new Duration(sb.ToString(), totalMonths, totalSeconds);
        });
    }


    private static BigDecimal AddTo(LocalDateTime reference, Duration duration)
    {
        LocalDateTime monthsAdded = reference.PlusMonths(duration.Months);
        return BigDecimal.ValueOf(monthsAdded.ToEpochSecond(ZoneOffset.Utc)).Add(duration.Seconds);
    }

    /// <summary>
    /// Compare two durations in the partial order of XML Schema (XML Schema 1.1 Part 2, section
    /// 3.3.6.2): by the results of adding both to each of the four reference dateTimes.
    /// </summary>
    private static Order CompareDurations(Duration left, Duration right)
    {
        if (left.Months == right.Months && left.Seconds.CompareTo(right.Seconds) == 0)
            return Order.Equal;
        Order? ret = null;
        foreach (var reference in DurationReferences)
        {
            Order cur = FromCompare(AddTo(reference, left).CompareTo(AddTo(reference, right)));
            if (ret == null)
                ret = cur;
            else
                if (ret != cur)
                    return Order.Indeterminate;
        }
        // Equal at all four references but different values cannot happen
        return ret == Order.Equal ? Order.Indeterminate : ret!.Value;
    }

    /// <summary>
    /// Model property: a restriction of xs:duration with one bound facet accepts a value exactly when
    /// it stands in the required relation to the bound in the partial order of durations; values like
    /// <code>P1M</code> and <code>P30D</code> are incomparable.
    /// </summary>
    [TestMethod]
    public void TestDurationBound()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Lists(Durations(), 7, 7), Generators.Ints(0, BoundFacets.Length - 1), (values, facet) => {
                                                                          string facetText = BoundFacets[facet];
                                                                          Duration bound = values[0];
                                                                          string facets = "<xs:" + facetText + " value=\"" + bound.Lexical + "\"/>";
                                                                          XsdSimpleType[]? types = Compile("duration", facets);
                                                                          Assert.IsNotNull(types, facets);
                                                                          foreach (var value in values)
                                                                          {
                                                                              Order order = CompareDurations(value, bound);
                                                                              AssertValid(types, facets + " " + value + " (" + order + ")", Satisfies(facetText, order), value.Lexical);
                                                                          }
                                                                      });
    }
}
