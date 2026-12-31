// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Numerics;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for value equality in the enumeration facet (XML Schema 1.1 Part 2, section
/// 4.3.5) and in <code>fixed</code> attribute values (XML Schema 1.1 Part 1, section 3.5.4.2): both
/// compare values, not lexical forms. Each generated lexical form carries a key that two forms share
/// exactly when their values are equal: numbers by their exact value, dateTimes by their instant (a
/// dateTime without timezone is never equal to one with a timezone), durations by months and
/// seconds, binary values by their octets, booleans by their truth value. For a union the value is
/// that of the first member type that accepts the lexical form, and values of different primitive
/// types are never equal.
/// </summary>
[TestClass]
public sealed class XsdValueEqualityPropertyTest
{
    /// <summary>The types of int)</summary>
    private static readonly string[] Types = { "boolean", "double", "float", "dateTime", "duration", "hexBinary", "base64Binary" };
    /// <summary>The types with an enumeration facet (Datatypes 1.1 3.3.2.3: xs:boolean has none), without the binary ones.</summary>
    private static readonly string[] NonBinaryTypes = { "double", "float", "dateTime", "duration" };
    private static readonly string[] BinaryTypes = { "hexBinary", "base64Binary" };

    private static readonly string[][] BooleanForms = [ [ "true", "1", " true " ], [ "false", "0", "\t0\n" ] ];
    /// <summary>Groups of equal durations</summary>
    private static readonly string[][] DurationForms = [ [ "P1D", "PT24H", "PT1440M", "PT86400S", "P0Y1D", "PT86400.0S" ],
                                                                                                              [ "P1Y", "P12M", "P0Y12M0D", "P1YT0S" ],
                                                                                                              [ "P0D", "PT0S", "-P0D", "P0Y", "-PT0.0S" ],
                                                                                                              [ "P1M", "P0Y1M" ],
                                                                                                              [ "P30D", "PT720H" ],
                                                                                                              [ "-P1D", "-PT24H" ],
                                                                                                              [ "P1Y1D", "P12MT24H" ] ];
    /// <summary>Groups of equal binary values: hexBinary, base64Binary</summary>
    private static readonly string[][] HexForms = [ [ "0a", "0A", " 0a " ], [ "ff00", "FF00", "fF00" ], [ "" ], [ "00" ] ];
    private static readonly string[][] Base64Forms = [ [ "QQ==", "Q Q = =", " QQ== " ], [ "AAAA", "A A A A" ], [ "" ], [ "AA==" ] ];
    /// <summary>Local dateTimes of the dateTime forms, and the seconds from the first</summary>
    private static readonly string[] DateTimes = { "2000-01-01T12:00:00", "2000-01-01T13:00:00", "2000-01-01T11:00:00", "1999-12-31T24:00:00", "2000-01-01T00:00:00" };
    private static readonly int[] DateTimeSeconds = { 0, 3600, -3600, -12 * 3600, -12 * 3600 };
    private static readonly string[] OffsetLexical = { "Z", "+00:00", "+01:00", "-01:00", "+12:00", "-12:00", "+13:00" };
    private static readonly int[] OffsetSeconds = { 0, 0, 3600, -3600, 12 * 3600, -12 * 3600, 13 * 3600 };

    /// <summary>A lexical form with the key of its value.</summary>
    private sealed record Form(string Lexical, string Key)
    {
        public override string ToString()
        {
            return "'" + Lexical + "'";
        }
    }

    /// <summary>A type with generated forms of its values.</summary>
    private sealed record FormCase(string Type, List<Form> Forms)
    {}

    private static Generator<Form> GroupForms(string[] [] groups)
    {
        return Generators.Ints(0, groups.Length - 1)
                                          .FlatMap(group => Generators.Of(groups[group])
                                                                                                      .Map(lexical => new Form(lexical, "g" + group)));
    }


    private static Generator<Form> FloatForms()
    {
        return Generators.Ints(-9, 9).FlatMap(nValue => Generators.Ints(0, 4).Map(format => {
            int n = nValue;
            if (n == 9)
                return new Form("INF", "INF");
            if (n == -9)
                return new Form("-INF", "-INF");
            BigDecimal value = BigDecimal.ValueOf(n).Divide(BigDecimal.ValueOf(4));
            string key = value.StripTrailingZeros().ToPlainString();
            string lexical = (format) switch
            {
                1 => value.SetScale(4).ToPlainString(), 2 => value.MovePointLeft(-2).ToPlainString() + "E-2", 3 =>(n >= 0 ? "+" : "") + value.ToPlainString(), 4 => value.MovePointLeft(1).ToPlainString() + "e1", _ => value.ToPlainString(), };
            return new Form(lexical, key);
        }));
    }


    private static Generator<Form> DateTimeForms(int timezoneMode)
    {
        int minOffset = timezoneMode == 1 ? 0 : -1;
        int maxOffset = timezoneMode == 0 ? -1 : OffsetLexical.Length - 1;
        return Generators.Ints(0, DateTimes.Length - 1)
                                          .FlatMap(local => Generators.Ints(minOffset, maxOffset).Map(offset => {
                                              int localCount = local;
                                              int offsetCount = offset;
                                              if (offsetCount < 0)
                                                  return new Form(DateTimes[localCount], "local " + DateTimeSeconds[localCount]);
                                              return new Form(DateTimes[localCount] + OffsetLexical[offsetCount], "utc " + (DateTimeSeconds[localCount] - OffsetSeconds[offsetCount]));
                                          }));
    }

    private static Generator<Form> FormsImpl(string type, int timezoneMode)
    {
        return (type) switch
        {
            "boolean" => GroupForms(BooleanForms),
                "double" or "float" => FloatForms(),
                "dateTime" => DateTimeForms(timezoneMode),
                "duration" => GroupForms(DurationForms),
                "hexBinary" => GroupForms(HexForms),
                _ => GroupForms(Base64Forms),
        };
    }


    private static Generator<FormCase> Cases(string[] types, int minForms, bool mixedTimezones)
    {
        return Generators.Ints(0, types.Length - 1)
                                          .FlatMap(type => Generators.Ints(0, 1)
                                                                                                    .FlatMap(timezoneMode => Generators.Lists(FormsImpl(types[type], mixedTimezones ? 2
                                                                                                        : timezoneMode), minForms, minForms + 6)
                                                                                                                                                                              .Map(forms => new FormCase(types[type], forms))));
    }

    /// <summary>
    /// Check that an enumeration facet with the first forms of the case as values accepts each form
    /// exactly when its value equals one of them, under both versions.
    /// </summary>
    private static void CheckEnumeration(FormCase @case, int @enum)
    {
        List<Form> forms = @case.Forms;
        StringBuilder facets = new StringBuilder();
        for (int i = 0; i < @enum; ++i)
            facets.Append("<xs:enumeration value=\"")
                          .Append(XsdPropertyTestHelper.Escape(forms[i].Lexical))
                          .Append("\"/>");
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSimpleType? type = XsdPropertyTestHelper.CompileRestriction(@case.Type, facets.ToString(), version);
            Assert.IsNotNull(type, @case.Type + " " + facets);
            foreach (var form in forms)
            {
                bool expected = false;
                for (int i = 0; i < @enum; ++i)
                    if (forms[i].Key.Equals(form.Key))
                        expected = true;
                Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(type, form.Lexical, version)), @case.Type + " " + facets + " " + form + " (" + version.ID + ")");
            }
        }
    }

    /// <summary>
    /// Check that an attribute declared with the first form of the case as fixed value accepts each
    /// form in an XSD 1.1 instance exactly when its value equals the fixed one.
    /// </summary>
    private static void CheckFixed(FormCase @case)
    {
        List<Form> forms = @case.Forms;
        Form @fixed = forms[0];
        string schemaText = XsdPropertyTestHelper.SchemaStart +
            "<xs:element name=\"r\"><xs:complexType><xs:attribute name=\"a\" type=\"xs:" +
            @case.Type +
                                                      "\" fixed=\"" +
                                                          XsdPropertyTestHelper.Escape(@fixed.Lexical) +
                                                          "\"/></xs:complexType></xs:element>" +
                                                          XsdPropertyTestHelper.SchemaEnd;
        XsdSchema? schema = XsdPropertyTestHelper.Compile(schemaText, XsdVersion.V11);
        Assert.IsNotNull(schema, schemaText);
        foreach (var form in forms)
        {
            string instance = "<r a=\"" + XsdPropertyTestHelper.Escape(form.Lexical) + "\"/>";
            Assert.AreEqual((form.Key.Equals(@fixed.Key)), (XsdPropertyTestHelper.IsValidInstance(schema, instance)), @case.Type + " fixed " + @fixed + " " + form);
        }
    }

    /// <summary>
    /// Model property: an enumeration facet with the first one to three forms as values accepts a
    /// form exactly when its value equals one of them, under both versions. The binary types and
    /// dateTimes with and without timezone in one case are left to the test below.
    /// </summary>
    [TestMethod]
    public void TestEnumerationComparesValues()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Cases(NonBinaryTypes, 4, false), Generators.Ints(1, 3), (@case, enumCount) => CheckEnumeration(@case, enumCount));
    }

    /// <summary>
    /// Model property for the binary types: the enumeration compares octets, so hexBinary
    /// <code>0a</code> equals <code>0A</code> and base64Binary <code>QQ==</code> equals
    /// <code>Q Q = =</code> (XML Schema 1.1 Part 2, sections 3.3.15 and 3.3.16: the value space is
    /// the set of octet sequences).
    /// </summary>
    [TestMethod]
    public void TestEnumerationComparesBinaryValues()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Cases(BinaryTypes, 4, false), Generators.Ints(1, 3), (@case, enumCount) => CheckEnumeration(@case, enumCount));
    }

    /// <summary>
    /// Model property for XSD 1.1: an attribute declared with a fixed value accepts an attribute value
    /// in an instance exactly when its value equals the fixed one. dateTimes with and without
    /// timezone in one case are left to the test below.
    /// </summary>
    [TestMethod]
    public void TestFixedAttributeComparesValues()
    {
        new PropertyChecker().SetTries(200).ForAll(Cases(Types, 2, false), XsdValueEqualityPropertyTest.CheckFixed);
    }

    /// <summary>
    /// Model property: a dateTime without timezone never equals one with a timezone (XML Schema 1.1
    /// Part 2, section 3.3.7 and appendix D.2.1; 1.0 section 3.2.7.4: there is no determinate order
    /// between <code>2000-01-20T12:00:00</code> and <code>2000-01-20T12:00:00Z</code>), neither in an
    /// enumeration nor as fixed value.
    /// </summary>
    [TestMethod]
    public void TestDateTimeWithAndWithoutTimezoneNeverEqual()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Cases(new string[] { "dateTime" }, 4, true), Generators.Ints(1, 3), (@case, enumCount) => {
                                                        CheckEnumeration(@case, enumCount);
                                                        CheckFixed(@case);
                                                    });
    }


    private static string? UnionKey(string lexical, bool intFirst)
    {
        string trimmed = lexical.Strip();
        string? @int = trimmed.Matches("[+-]?[0-9]+") ? "int " + int.Parse(trimmed) : null;
        string? boolean;
        if (trimmed.Equals("true") || trimmed.Equals("1"))
            boolean = "boolean true";
        else
            if (trimmed.Equals("false") || trimmed.Equals("0"))
                boolean = "boolean false";
            else
                boolean = null;
        if (intFirst)
            return @int != null ? @int : boolean;
        return boolean != null ? boolean : @int;
    }

    /// <summary>
    /// Model property for enumerations on unions (XML Schema 1.1 Part 2, section 4.1.2.3): the value
    /// of a lexical form is that of the first member type that accepts it, and an
    /// <code>xs:int</code> value never equals an <code>xs:boolean</code> one. With
    /// <code>memberTypes="xs:int xs:boolean"</code> and the enumeration value <code>1</code> (the
    /// integer 1), <code>01</code> is accepted and <code>true</code> is not; with the member types in
    /// the other order <code>1</code> is the boolean true, so <code>true</code> is accepted and
    /// <code>01</code> is not.
    /// </summary>
    [TestMethod]
    public void TestUnionEnumerationUsesFirstMember()
    {
        string[] lexicals = { "1", "01", "+1", "true", "0", "false", "2", " 1 ", "x" };
        new PropertyChecker().SetTries(100)
                                                    .ForAll(Generators.Booleans(), Generators.Ints(0, lexicals.Length - 1), Generators.Lists(Generators.Ints(0, lexicals.Length - 1), 1, 6), (intFirst, @enum, values) => {
                                                                          bool intFirstFlag = intFirst;
                                                                          string enumText = lexicals[@enum];
                                                                          string schema = XsdPropertyTestHelper.SchemaStart +
                                                                              "<xs:simpleType name=\"u\"><xs:union memberTypes=\"" +
                                                                              (intFirstFlag ? "xs:int xs:boolean" : "xs:boolean xs:int") +
                                                                              "\"/></xs:simpleType>" +
                                                                              "<xs:simpleType name=\"t\"><xs:restriction base=\"u\">" +
                                                                              "<xs:enumeration value=\"" +
                                                                              enumText +
                                                                              "\"/></xs:restriction></xs:simpleType>" +
                                                                              XsdPropertyTestHelper.SchemaEnd;
                                                                          XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
                                                                          string? enumKey = UnionKey(enumText, intFirstFlag);
                                                                          // An enumeration value outside the value space is a schema error
                                                                          Assert.AreEqual((enumKey != null), (schemas != null), schema);
                                                                          if (schemas != null)
                                                                              foreach (var value in values)
                                                                              {
                                                                                  string valueText = lexicals[value];
                                                                                  bool expected = enumKey!.Equals(UnionKey(valueText, intFirstFlag));
                                                                                  for (int i = 0; i < 2; ++i)
                                                                                  {
                                                                                      XsdVersion version = i == 0 ? XsdVersion.V10 : XsdVersion.V11;
                                                                                      Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(XsdPropertyTestHelper.GetType(schemas[i]), valueText, version)), schema + " '" + valueText + "' (" + version.ID + ")");
                                                                                  }
                                                                              }
                                                                      });
    }

}
