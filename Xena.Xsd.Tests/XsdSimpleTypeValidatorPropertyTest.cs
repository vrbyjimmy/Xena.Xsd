// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the value checks of the built-in simple types in
/// XsdSimpleTypeValidator: every raw value (with surrounding and inner XML whitespace) is
/// checked against a restriction of the built-in type without facets, and the verdict is compared
/// with a reference derived from XML Schema 1.1 Part 2 (the whiteSpace collapse of section 4.3.6,
/// the lexical spaces of section 3.3 and the value spaces of the integer types of section 3.4).
/// </summary>
[TestClass]
public sealed class XsdSimpleTypeValidatorPropertyTest
{
    private static readonly Pattern IntegerGrammar = Pattern.Compile("[+-]?[0-9]+");
    private static readonly Pattern DecimalGrammar = Pattern.Compile("[+-]?(?:[0-9]+(?:\\.[0-9]*)?|\\.[0-9]+)");
    /// <summary>XSD 1.1 Part 2, section 3.3.5.1 (doubleRep, also floatRep).</summary>
    private static readonly Pattern DoubleGrammar11 = Pattern.Compile("[+-]?(?:[0-9]+(?:\\.[0-9]*)?|\\.[0-9]+)(?:[Ee][+-]?[0-9]+)?|[+-]?INF|NaN");
    /// <summary>
    /// XSD 1.0 Part 2, section 3.2.5.1: as in 1.1, but the positive infinity is only <code>INF</code>
    /// (<code>+INF</code> was added by XSD 1.1).
    /// </summary>
    private static readonly Pattern DoubleGrammar10 = Pattern.Compile("[+-]?(?:[0-9]+(?:\\.[0-9]*)?|\\.[0-9]+)(?:[Ee][+-]?[0-9]+)?|-?INF|NaN");
    private static readonly Pattern LanguageGrammar = Pattern.Compile("[a-zA-Z]{1,8}(?:-[a-zA-Z0-9]{1,8})*");
    private const string Whitespace = " \t\n\r";

    /// <summary>A built-in integer type with its value space bounds.</summary>
    private sealed record IntType(string Name, BigInteger? Min, BigInteger? Max)
    {
        internal bool IsInRange(BigInteger value)
        {
            return (Min == null || value.CompareTo(Min) >= 0) && (Max == null || value.CompareTo(Max) <= 0);
        }
    }

    private static readonly IntType[] IntTypes = { new IntType("integer", null, null),
        new IntType("long", new BigInteger(long.MinValue), new BigInteger(long.MaxValue)),
        new IntType("int", new BigInteger(int.MinValue), new BigInteger(int.MaxValue)),
        new IntType("short", new BigInteger(short.MinValue), new BigInteger(short.MaxValue)),
        new IntType("byte", new BigInteger(sbyte.MinValue), new BigInteger(sbyte.MaxValue)),
        new IntType("nonNegativeInteger", BigInteger.Zero, null),
        new IntType("positiveInteger", BigInteger.One, null),
        new IntType("nonPositiveInteger", null, BigInteger.Zero),
        new IntType("negativeInteger", null, BigInteger.One.Negate()),
        new IntType("unsignedLong", BigInteger.Zero, new BigInteger(2).Pow(64).Subtract(BigInteger.One)),
        new IntType("unsignedInt", BigInteger.Zero, new BigInteger(4294967295L)),
        new IntType("unsignedShort", BigInteger.Zero, new BigInteger(65535)),
        new IntType("unsignedByte", BigInteger.Zero, new BigInteger(255)) };

    private static readonly Dictionary<string, XsdSimpleType> TypeCache = new();


    private static XsdSimpleType Builtin(string builtin, XsdVersion version)
    {
        return TypeCache.ComputeIfAbsent(builtin + "/" + version.ID, k => {
            Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
                "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:" +
                builtin +
                "\"/></xs:simpleType></xs:schema>", null, version);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            return (XsdSimpleType)compiled.Schema!.types.Get(new XsdName("", "t"))!;
        });
    }

    private static bool IsValid(string builtin, XsdVersion version, string raw)
    {
        try
        {
            XsdSimpleTypeValidator.Validate(Builtin(builtin, version), raw, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    /// <summary>
    /// The whiteSpace collapse of XSD Part 2, section 4.3.6: tab, line feed and carriage return become
    /// spaces, runs of spaces become one, leading and trailing spaces are removed.
    /// </summary>
    private static string Collapse(string s)
    {
        string runs = s.ReplaceAll("[\t\n\r ]+", " ");
        return runs.ReplaceAll("^ | $", "");
    }


    private static Generator<string> WithWhitespace(Generator<string> values)
    {
        return values.FlatMap(value => Generators.Strings(Whitespace, 0, 2)
                                                                                                .FlatMap(before => Generators.Strings(Whitespace, 0, 2)
                                                                                                                                                              .Map(after => before +
                                                                                                                                                                  value +
                                                                                                                                                                  after)));
    }


    private static Generator<BigInteger> IntegerValues()
    {
        List<BigInteger> bounds = [BigInteger.Zero];
        foreach (var type in IntTypes)
        {
            if (type.Min != null)
                bounds.Add(type.Min.Value.IntValue());
            if (type.Max != null)
                bounds.Add(type.Max.Value.IntValue());
        }
        Generator<BigInteger> nearBounds = Generators.Of(bounds.ToArray())
                                                                                                                    .FlatMap(bound => Generators.Ints(-2, 2)
                                                                                                                                                                                .Map(delta => bound.Add(new BigInteger(delta))));
        Generator<BigInteger> longs = Generators.Longs().Map(x => new BigInteger(x));
        Generator<BigInteger> huge = Generators.Strings("0123456789", 20, 30)
                                                                                                        .FlatMap(digits => Generators.Booleans()
                                                                                                                                                                      .Map(neg => JavaExtensions.ParseBigInteger((neg ? "-"
                                                                                                                                                                          : "") +
                                                                                                                                                                          "1" +
                                                                                                                                                                          digits)));
        return Generators.OneOf(nearBounds, longs, huge);
    }

    /// <summary>
    /// Model property for the integer types: a value with an optional plus sign, leading zeros, a
    /// negative zero and surrounding whitespace is valid exactly when the integer it denotes is in the
    /// value space of the type, and XSD 1.0 and 1.1 agree.
    /// </summary>
    [TestMethod]
    public void TestIntegerTypesMatchRange()
    {
        new PropertyChecker().SetTries(1500)
                                                    .ForAll(Generators.Of(IntTypes), IntegerValues(), Generators.Ints(0, 7), Generators.Strings(Whitespace, 0, 2), (type, value, format, space) => {
                                                                          int formatCount = format;
                                                                          string digits = value.Abs().ToString();
                                                                          if ((formatCount & 2) != 0)
                                                                              digits = "00" + digits;
                                                                          string sign;
                                                                          if (value.Signum < 0 || (value.Signum == 0 && (formatCount & 4) != 0))
                                                                              sign = "-";
                                                                          else
                                                                              sign = (formatCount & 1) != 0 ? "+" : "";
                                                                          string raw = space + sign + digits + space;
                                                                          bool expected = type.IsInRange(value);
                                                                          Assert.IsTrue(expected == IsValid(type.Name, XsdVersion.V11, raw), type.Name + " '" + raw + "'");
                                                                          Assert.IsTrue(expected == IsValid(type.Name, XsdVersion.V10, raw), type.Name + " '" + raw + "' (1.0)");
                                                                      });
    }

    /// <summary>
    /// Oracle property for arbitrary strings of integer-like characters: valid exactly when the
    /// collapsed string matches <code>[+-]?[0-9]+</code> and its value is in the range of the type.
    /// </summary>
    [TestMethod]
    public void TestIntegerTypesOnArbitraryStrings()
    {
        new PropertyChecker().SetTries(1500)
                                                    .ForAll(Generators.Of(IntTypes), Generators.Strings("+-019 \t.٣", 0, 6), (type, raw) => {
                                                                          string collapsed = Collapse(raw);
                                                                          bool expected = IntegerGrammar.Matcher(collapsed).Matches() &&
                                                                              type.IsInRange(BigInteger.Parse(collapsed, CultureInfo.InvariantCulture));
                                                                          Assert.IsTrue(expected == IsValid(type.Name, XsdVersion.V11, raw), type.Name + " '" + raw + "'");
                                                                      });
    }

    /// <summary>
    /// Oracle property for xs:decimal: valid exactly when the collapsed value matches
    /// <code>[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)</code>, in XSD 1.0 and 1.1.
    /// </summary>
    [TestMethod]
    public void TestDecimal()
    {
        new PropertyChecker().SetTries(1500).ForAll(Generators.Strings("0+-.9 \te", 0, 7), raw => {
            bool expected = DecimalGrammar.Matcher(Collapse(raw)).Matches();
            Assert.IsTrue(expected == IsValid("decimal", XsdVersion.V11, raw), "'" + raw + "'");
            Assert.IsTrue(expected == IsValid("decimal", XsdVersion.V10, raw), "'" + raw + "' (1.0)");
        });
    }

    /// <summary>
    /// Oracle property for xs:boolean: valid exactly when the collapsed value is one of
    /// <code>true</code>, <code>false</code>, <code>1</code> and <code>0</code>.
    /// </summary>
    [TestMethod]
    public void TestBoolean()
    {
        Generator<string> values = Generators.OneOf(WithWhitespace(Generators.Of("true", "false", "1", "0", "TRUE", "True", "01", "yes", "")), Generators.Strings("tf01 \t", 0, 3));
        new PropertyChecker().SetTries(500).ForAll(values, raw => {
            string collapsed = Collapse(raw);
            bool expected = collapsed.Equals("true") ||
                collapsed.Equals("false") ||
                collapsed.Equals("1") ||
                collapsed.Equals("0");
            Assert.IsTrue(expected == IsValid("boolean", XsdVersion.V11, raw), "'" + raw + "'");
            Assert.IsTrue(expected == IsValid("boolean", XsdVersion.V10, raw), "'" + raw + "' (1.0)");
        });
    }

    /// <summary>
    /// Oracle property for xs:double and xs:float under XSD 1.1: valid exactly when the collapsed
    /// value matches the doubleRep production (finite numerals of any magnitude, <code>INF</code>,
    /// <code>+INF</code>, <code>-INF</code> and <code>NaN</code>).
    /// </summary>
    [TestMethod]
    public void TestDoubleAndFloat11()
    {
        Generator<string> values = Generators.OneOf(Generators.Strings("0.9eE+- \t", 0, 7), WithWhitespace(Generators.Of("INF", "-INF", "+INF", "NaN", "-NaN", "+NaN", "inf", "nan", "Infinity", "1e400", "-1E-400")));
        new PropertyChecker().SetTries(1500).ForAll(values, raw => {
            bool expected = DoubleGrammar11.Matcher(Collapse(raw)).Matches();
            Assert.IsTrue(expected == IsValid("double", XsdVersion.V11, raw), "double '" + raw + "'");
            Assert.IsTrue(expected == IsValid("float", XsdVersion.V11, raw), "float '" + raw + "'");
        });
    }

    /// <summary>
    /// Oracle property for xs:double and xs:float under XSD 1.0: as under 1.1, but <code>+INF</code>
    /// is not in the lexical space.
    /// </summary>
    [TestMethod]
    public void TestDoubleAndFloat10()
    {
        Generator<string> values = Generators.OneOf(Generators.Strings("0.9eE+- \t", 0, 7), WithWhitespace(Generators.Of("INF", "-INF", "+INF", "NaN")));
        new PropertyChecker().SetTries(1000).ForAll(values, raw => {
            bool expected = DoubleGrammar10.Matcher(Collapse(raw)).Matches();
            Assert.IsTrue(expected == IsValid("double", XsdVersion.V10, raw), "double '" + raw + "'");
            Assert.IsTrue(expected == IsValid("float", XsdVersion.V10, raw), "float '" + raw + "'");
        });
    }

    /// <summary>
    /// Oracle property for xs:language: valid exactly when the collapsed value matches
    /// <code>[a-zA-Z]{1,8}(-[a-zA-Z0-9]{1,8})*</code>.
    /// </summary>
    [TestMethod]
    public void TestLanguage()
    {
        new PropertyChecker().SetTries(1500).ForAll(Generators.Strings("aZ9- \té", 0, 14), raw => {
            bool expected = LanguageGrammar.Matcher(Collapse(raw)).Matches();
            Assert.IsTrue(expected == IsValid("language", XsdVersion.V11, raw), "'" + raw + "'");
            Assert.IsTrue(expected == IsValid("language", XsdVersion.V10, raw), "'" + raw + "' (1.0)");
        });
    }

    /// <summary>
    /// Model property for xs:date under XSD 1.1 (years 0001 to 9999): valid exactly when the month is
    /// 1 to 12, the day exists in that month of the proleptic Gregorian calendar (leap years included)
    /// and the timezone is <code>Z</code> or an offset of at most 14 hours with minutes below 60.
    /// </summary>
    [TestMethod]
    public void TestDate()
    {
        Generator<int> years = Generators.OneOf(Generators.Of((2000), (1900), (2024), (2023), (2100), (400), (1)), Generators.Ints(1, 9999));
        Generator<string> timezones = Generators.Of("", "Z", "+14:00", "-14:00", "+14:01", "+15:00", "-00:00", "+05:30", "+05:60", "+5:30", "z");
        new PropertyChecker().SetTries(1500)
                                                    .ForAll(years, Generators.Ints(0, 13), Generators.Ints(0, 32), timezones, (year, month, day, tz) => {
                                                                          int yearCount = year;
                                                                          int monthCount = month;
                                                                          int dayCount = day;
                                                                          string raw = (10000 + yearCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              "-" +
                                                                              (100 + monthCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              "-" +
                                                                              (100 + dayCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              tz;
                                                                          bool tzValid = tz.Length == 0 ||
                                                                              tz.Equals("Z") ||
                                                                              tz.Equals("+14:00") ||
                                                                              tz.Equals("-14:00") ||
                                                                              tz.Equals("-00:00") ||
                                                                              tz.Equals("+05:30");
                                                                          bool expected = tzValid &&
                                                                              monthCount >= 1 &&
                                                                              monthCount <= 12 &&
                                                                              dayCount >= 1 &&
                                                                              JavaExtensions.IsValidDay(yearCount, monthCount, dayCount);
                                                                          Assert.IsTrue(expected == IsValid("date", XsdVersion.V11, raw), raw);
                                                                      });
    }

    /// <summary>
    /// Model property for xs:time under XSD 1.1: valid exactly when hours, minutes and seconds are in
    /// range (seconds below 60, no leap second) or the value is the end of day <code>24:00:00</code>
    /// with only zero fraction digits, and a fraction has at least one digit.
    /// </summary>
    [TestMethod]
    public void TestTime()
    {
        Generator<string> fractions = Generators.Of("", ".0", ".000", ".5", ".", ".999");
        new PropertyChecker().SetTries(1500)
                                                    .ForAll(Generators.Ints(0, 25), Generators.Ints(0, 61), Generators.Ints(0, 61), fractions, (hour, minute, second, fraction) => {
                                                                          int hourCount = hour;
                                                                          int minuteCount = minute;
                                                                          int secondCount = second;
                                                                          string raw = (100 + hourCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              ":" +
                                                                              (100 + minuteCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              ":" +
                                                                              (100 + secondCount).ToString(CultureInfo.InvariantCulture)[1..] +
                                                                              fraction;
                                                                          bool fractionValid = !fraction.Equals(".");
                                                                          bool zeroFraction = fraction.Replace("0", "").Length <= 1;
                                                                          bool expected = fractionValid &&
                                                                              ((hourCount < 24 && minuteCount < 60 && secondCount < 60) ||
                                                                              (hourCount == 24 &&
                                                                              minuteCount == 0 &&
                                                                              secondCount == 0 &&
                                                                              zeroFraction));
                                                                          Assert.IsTrue(expected == IsValid("time", XsdVersion.V11, raw), raw);
                                                                      });
    }

    /// <summary>
    /// Model property for xs:duration: a value built from optional year, month, day, hour, minute and
    /// second components (seconds possibly with a fraction), an optional sign and an optional
    /// <code>T</code> is valid exactly when it has at least one component and a <code>T</code> is
    /// followed by at least one time component; XSD 1.0 and 1.1 agree.
    /// </summary>
    [TestMethod]
    public void TestDuration()
    {
        new PropertyChecker().SetTries(1000).ForAll(Generators.Lists(Generators.Booleans(), 9, 9), flags => {
            bool neg = flags[0];
            bool year = flags[1];
            bool month = flags[2];
            bool day = flags[3];
            bool hour = flags[4];
            bool minute = flags[5];
            bool second = flags[6];
            bool forceT = flags[7];
            bool fraction = flags[8];
            bool anyTime = hour || minute || second;
            StringBuilder sb = new StringBuilder();
            if (neg)
                sb.Append('-');
            sb.Append('P');
            if (year)
                sb.Append("1Y");
            if (month)
                sb.Append("2M");
            if (day)
                sb.Append("3D");
            if (anyTime || forceT)
                sb.Append('T');
            if (hour)
                sb.Append("4H");
            if (minute)
                sb.Append("5M");
            if (second)
                sb.Append(fraction ? "6.25S" : "6S");
            string raw = sb.ToString();
            bool expected = (year || month || day || anyTime) && (anyTime || !forceT);
            Assert.IsTrue(expected == IsValid("duration", XsdVersion.V11, raw), raw);
            Assert.IsTrue(expected == IsValid("duration", XsdVersion.V10, raw), raw + " (1.0)");
        });
    }

    /// <summary>
    /// Agreement property: for every built-in type without a version difference in its lexical space
    /// that is checked here, XSD 1.0 and 1.1 give the same verdict on arbitrary short strings.
    /// </summary>
    [TestMethod]
    public void TestVersionsAgree()
    {
        List<string> types = ["integer",
            "decimal",
            "boolean",
            "hexBinary",
            "base64Binary",
            "NCName",
            "Name",
            "NMTOKEN",
            "language",
            "unsignedByte"];
        new PropertyChecker().SetTries(2000)
                                                    .ForAll(Generators.Of(types.ToArray()), Generators.Strings("aA1:+-. =_é\t", 0, 6), (type, raw) => Assert.AreEqual((IsValid(type, XsdVersion.V10, raw)), (IsValid(type, XsdVersion.V11, raw)), type + " '" + raw + "'"));
    }
}
