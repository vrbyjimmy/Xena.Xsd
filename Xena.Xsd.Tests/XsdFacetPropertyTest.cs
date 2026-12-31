// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using System.Numerics;
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Numerics;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the constraining facets (XML Schema 1.1 Part 2, section 4.3): a
/// restriction is built from generated facet values, compiled under XSD 1.0 and 1.1, and every
/// generated value must be accepted exactly when a reference predicate on the value space says so.
/// The schema constraints between facets (min below max, fractionDigits not above totalDigits,
/// minLength not above maxLength) are checked as well.
/// </summary>
[TestClass]
public sealed class XsdFacetPropertyTest
{
    private static readonly BigDecimal Four = BigDecimal.ValueOf(4);

    /// <summary>
    /// Compile the simple type <code>t</code> restricting <code>xs:sBase</code> with the passed facets
    /// under both versions; both versions must give the same schema verdict.
    /// </summary>
    private static XsdSimpleType[]? CompileImpl(string @base, string facets)
    {
        string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:" +
            @base +
                                                      "\">" +
                                                          facets +
                                                          "</xs:restriction></xs:simpleType></xs:schema>";
        Compiled compiled10 = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        Compiled compiled11 = XsdTestSupport.Compile(schema, null, XsdVersion.V11);
        Assert.AreNotEqual(Verdict.Unsupported, compiled10.Verdict, compiled10.Message);
        Assert.AreEqual(compiled10.Verdict, compiled11.Verdict, facets + " (1.0 vs 1.1)");
        if (compiled10.Verdict != Verdict.Valid)
            return null;
        XsdName name = new XsdName("", "t");
        return new XsdSimpleType[] { (XsdSimpleType)compiled10.Schema!.types.Get(name)!,
            (XsdSimpleType)compiled11.Schema!.types.Get(name)! };
    }

    private static bool IsValid(XsdSimpleType type, string raw, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.Validate(type, raw, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    /// <summary>Check a value against the types of both versions.</summary>
    private static void AssertValid(XsdSimpleType[] types, string message, bool expected, string raw)
    {
        Assert.IsTrue(expected == IsValid(types[0], raw, XsdVersion.V10), message + " (1.0)");
        Assert.IsTrue(expected == IsValid(types[1], raw, XsdVersion.V11), message + " (1.1)");
    }


    private static BigDecimal Quarter(int n, bool integer)
    {
        BigDecimal value = BigDecimal.ValueOf(n);
        return integer ? value : value.Divide(Four);
    }


    private static string FormatInteger(int n, int format)
    {
        return (format) switch
        {
            1 => n + ".0",
                2 => n < 0 ? "-0" + -n : "0" + n,
                3 => n + ".00",
                4 => n < 0 ? Convert.ToString(n) : "+" + n,
                _ => Convert.ToString(n),
        };
    }

    /// <summary>
    /// Model property for the bound facets on xs:decimal and xs:integer: with a lower bound
    /// (minInclusive or minExclusive) and an upper bound (maxInclusive or maxExclusive) the schema is
    /// valid when the lower bound is below the upper one and invalid when it is above; a valid
    /// restriction accepts a value exactly when it lies within the bounds.
    /// </summary>
    [TestMethod]
    public void TestBoundFacets()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Ints(-20, 20), Generators.Ints(-20, 20), Generators.Ints(0, 7), Generators.Lists(Generators.Ints(-25, 25), 1, 6), (lower, upper, flags, values) => {
                                                                          int flagsCount = flags;
                                                                          bool minInclusive = (flagsCount & 1) != 0;
                                                                          bool maxInclusive = (flagsCount & 2) != 0;
                                                                          bool integer = (flagsCount & 4) != 0;
                                                                          BigDecimal low = Quarter(lower, integer);
                                                                          BigDecimal high = Quarter(upper, integer);
                                                                          string facets = "<xs:" +
                                                                              (minInclusive ? "minInclusive" : "minExclusive") +
                                                                              " value=\"" +
                                                                              low.ToPlainString() +
                                                                              "\"/><xs:" +
                                                                              (maxInclusive ? "maxInclusive" : "maxExclusive") +
                                                                              " value=\"" +
                                                                              high.ToPlainString() +
                                                                              "\"/>";
                                                                          XsdSimpleType[]? types = CompileImpl(integer ? "integer" : "decimal", facets);
                                                                          int cmp = low.CompareTo(high);
                                                                          if (cmp < 0)
                                                                              Assert.IsNotNull(types, facets + " must compile");
                                                                          if (cmp > 0)
                                                                              Assert.IsNull(types, facets + " must not compile");
                                                                          if (types != null)
                                                                              foreach (var value in values)
                                                                              {
                                                                                  BigDecimal v = Quarter(value, integer);
                                                                                  bool expected = (minInclusive ? v.CompareTo(low) >= 0
                                                                                      : v.CompareTo(low) > 0) &&
                                                                                      (maxInclusive ? v.CompareTo(high) <= 0
                                                                                      : v.CompareTo(high) < 0);
                                                                                  AssertValid(types, facets + " " + v, expected, v.ToPlainString());
                                                                              }
                                                                      });
    }

    /// <summary>
    /// Model property for the length facets on xs:string: <code>length</code>, <code>minLength</code>,
    /// <code>maxLength</code> and both of the latter count characters (code points, not UTF-16 units);
    /// <code>minLength</code> above <code>maxLength</code> is a schema error.
    /// </summary>
    [TestMethod]
    public void TestStringLengthFacets()
    {
        Generator<string> strings = Generators.Lists(Generators.Of(('a'), (0xE9), (0x1F600), (' ')), 0, 7)
                                                                                                      .Map(codePoints => {
                                                                                                          StringBuilder sb = new StringBuilder();
                                                                                                          foreach (var cp in codePoints)
                                                                                                              sb.AppendCodePoint(cp);
                                                                                                          return sb.ToString();
                                                                                                      });
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Ints(0, 3), Generators.Ints(0, 5), Generators.Ints(0, 5), Generators.Lists(strings, 1, 6), (variant, a, b, values) => {
                                                                          int variantCount = variant;
                                                                          int aCount = a;
                                                                          int bCount = b;
                                                                          string facets = (variantCount) switch
                                                                          {
                                                                              0 => "<xs:length value=\"" + aCount + "\"/>", 1 => "<xs:minLength value=\"" +
                                                                                  aCount +
                                                                                  "\"/><xs:maxLength value=\"" +
                                                                                  bCount +
                                                                                  "\"/>", 2 => "<xs:minLength value=\"" + aCount + "\"/>", _ => "<xs:maxLength value=\"" + bCount + "\"/>", };
                                                                          XsdSimpleType[]? types = CompileImpl("string", facets);
                                                                          Assert.AreEqual((variantCount != 1 || aCount <= bCount), (types != null), facets);
                                                                          if (types != null)
                                                                              foreach (var value in values)
                                                                              {
                                                                                  int len = value.CodePointCount(0, value.Length);
                                                                                  bool expected = (variantCount) switch
                                                                                  {
                                                                                      0 => len == aCount, 1 => len >= aCount && len <= bCount, 2 => len >= aCount, _ => len <= bCount, };
                                                                                  AssertValid(types, facets + " '" + value + "'", expected, value);
                                                                              }
                                                                      });
    }

    /// <summary>
    /// Model property for the length facet on xs:hexBinary and xs:base64Binary: the length is measured
    /// in octets, so a value is accepted exactly when it encodes that many bytes, whatever the padding
    /// and the spaces of the base64 form.
    /// </summary>
    [TestMethod]
    public void TestBinaryLengthFacet()
    {
        new PropertyChecker().SetTries(200)
                                                    .ForAll(Generators.Ints(0, 6), Generators.Lists(Generators.ByteArrays(0, 8), 1, 6), (length, values) => {
                                                                          int lengthCount = length;
                                                                          string facets = "<xs:length value=\"" + lengthCount + "\"/>";
                                                                          XsdSimpleType[]? hex = CompileImpl("hexBinary", facets);
                                                                          XsdSimpleType[]? b64 = CompileImpl("base64Binary", facets);
                                                                          foreach (var bytes in values)
                                                                          {
                                                                              bool expected = bytes.Length == lengthCount;
                                                                              string hexText = JavaExtensions.Hex(bytes);
                                                                              AssertValid(hex!, facets + " " + hexText, expected, hexText);
                                                                              string b64Text = Convert.ToBase64String(bytes);
                                                                              AssertValid(b64!, facets + " " + b64Text, expected, b64Text);
                                                                              string spaced = string.Join(" ", b64Text.JavaSplit(""));
                                                                              AssertValid(b64!, facets + " " + spaced, expected, " " + spaced + "\n");
                                                                          }
                                                                      });
    }

    /// <summary>
    /// Model property for totalDigits and fractionDigits on xs:decimal (XSD 1.1 Part 2, sections
    /// 4.3.11 and 4.3.12): a value is accepted exactly when it can be written as
    /// <code>i &amp;times; 10&lt;sup>-n&lt;/sup></code> with <code>|i| &lt; 10&lt;sup>totalDigits&lt;/sup></code>,
    /// <code>n &amp;le; totalDigits</code> and <code>n &amp;le; fractionDigits</code>, with the smallest such
    /// <code>n</code>. Leading and trailing zeros of the lexical form do not count. fractionDigits
    /// above totalDigits is a schema error.
    /// </summary>
    [TestMethod]
    public void TestDigitFacets()
    {
        Generator<string> decimals = Generators.Of("", "+", "-")
                                                                                                        .FlatMap(sign => Generators.Strings("0123456789", 0, 6)
                                                                                                                                                                  .FlatMap(@int => Generators.OneOf(Generators.Constant(""), Generators.Strings("0123456789", 0, 6)
                                                                                                                                                                                                                                                              .Map(frac => "." +
                                                                                                                                                                                                                                                                  frac))
                                                                                                                                                                                                                          .Map(frac => sign +
                                                                                                                                                                                                                              @int +
                                                                                                                                                                                                                                                        frac)));
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Ints(1, 5), Generators.Ints(0, 6), Generators.Lists(decimals, 1, 6), (total, fraction, values) => {
                                                                          int totalCount = total;
                                                                          int fractionCount = fraction;
                                                                          string facets = "<xs:totalDigits value=\"" +
                                                                              totalCount +
                                                                              "\"/><xs:fractionDigits value=\"" +
                                                                              fractionCount +
                                                                              "\"/>";
                                                                          XsdSimpleType[]? types = CompileImpl("decimal", facets);
                                                                          Assert.AreEqual((fractionCount <= totalCount), (types != null), facets);
                                                                          if (types != null)
                                                                              foreach (var valueText in values)
                                                                              {
                                                                                  string digits = valueText.ReplaceAll("[+.-]", "");
                                                                                  if (digits.Length == 0)
                                                                                      continue;
                                                                                  BigDecimal value = BigDecimal.Parse(valueText).StripTrailingZeros();
                                                                                  if (value.Scale < 0)
                                                                                      value = value.SetScale(0);
                                                                                  bool expected = value.Unscaled
                                                                                      .Abs()
                                                                                                                                                  .CompareTo(new BigInteger(10).Pow(totalCount)) < 0 &&
                                                                                                                                                      value.Scale <= totalCount &&
                                                                                                                                                      value.Scale <= fractionCount;
                                                                                  AssertValid(types, facets + " " + valueText, expected, valueText);
                                                                              }
                                                                      });
    }

    /// <summary>
    /// Model property for the enumeration facet: on xs:string a value is accepted exactly when it is
    /// one of the enumerated strings; on xs:decimal exactly when it equals one of them in the value
    /// space, whatever lexical forms (leading zeros, zero fraction, plus sign) both sides use.
    /// </summary>
    [TestMethod]
    public void TestEnumeration()
    {
        Generator<string> strings = Generators.Strings("ab", 0, 2);
        Generator<string> decimals = Generators.Ints(-3, 3)
                                                                                                        .FlatMap(n => Generators.Ints(0, 4)
                                                                                                                                                            .Map(format => FormatInteger(n, format)));
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Booleans(), Generators.Lists(strings, 1, 4), Generators.Lists(decimals, 1, 4), Generators.Lists(Generators.OneOf(strings, decimals), 1, 6), (@decimal, stringEnum, decimalEnum, values) => {
                                                                          bool decimalFlag = @decimal;
                                                                          List<string> @enum = decimalFlag ? decimalEnum : stringEnum;
                                                                          StringBuilder facets = new StringBuilder();
                                                                          foreach (var enumText in @enum)
                                                                              facets.Append("<xs:enumeration value=\"").Append(enumText).Append("\"/>");
                                                                          string facetsText = facets.ToString();
                                                                          XsdSimpleType[]? types = CompileImpl(decimalFlag ? "decimal" : "string", facetsText);
                                                                          Assert.AreNotEqual(null, types, facetsText + " must compile");
                                                                          foreach (var value in values)
                                                                          {
                                                                              bool expected = false;
                                                                              if (decimalFlag)
                                                                              {
                                                                                  // A value outside the lexical space of xs:decimal matches
                                                                                  // nothing
                                                                                  if (value.Matches("[+-]?[0-9]+(\\.[0-9]*)?"))
                                                                                      foreach (var enumText in @enum)
                                                                                          if (BigDecimal.Parse(enumText).CompareTo(BigDecimal.Parse(value)) == 0)
                                                                                              expected = true;
                                                                              }
                                                                              else
                                                                                  expected = @enum.Contains(value);
                                                                              AssertValid(types!, facetsText + " '" + value + "'", expected, value);
                                                                          }
                                                                      });
    }
}
