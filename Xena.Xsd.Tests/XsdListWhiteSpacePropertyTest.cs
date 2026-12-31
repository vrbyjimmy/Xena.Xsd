// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;
using System.Text;
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the whiteSpace facet (XML Schema 1.1 Part 2, section 4.3.6) and for list
/// types (section 2.4.1.2 and 4.3.1 to 4.3.5 for lists): the expected verdicts are computed from a
/// Java implementation of the normalisation (<code>replace</code> turns tab, line feed and carriage
/// return into spaces, <code>collapse</code> also merges runs of spaces and strips leading and
/// trailing ones), the length facets count characters of the normalised value or items of a list,
/// the pattern facet applies to the normalised value, and the enumeration of a list type compares
/// the item values one by one.
/// </summary>
[TestClass]
public sealed class XsdListWhiteSpacePropertyTest
{
    private static readonly string[] WhiteSpace = { "preserve", "replace", "collapse" };
    /// <summary>Patterns of the whiteSpace test, XSD and Java form (both match the whole value)</summary>
    private static readonly string[][] Patterns = [ [ "[ab ]*", "[ab ]*" ],
                                                                                                  [ "\\S*", "[^ \\t\\n\\r]*" ],
                                                                                                  [ "a.*", "a[^\\n\\r]*" ],
                                                                                                  [ ".* .*", "[^\\n\\r]* [^\\n\\r]*" ],
                                                                                                  [ "(\\s?[ab]+)*", "(?:[ \\t\\n\\r]?[ab]+)*" ] ];
    /// <summary>Items of the generated lists: valid xs:int forms and invalid ones</summary>
    private static readonly string[] ListItems = { "1",
        "-2",
        "007",
        "+3",
        "01",
        "0",
        "-0",
        "2147483647",
        "2147483648",
        "x",
        "1.5" };
    private static readonly string[] Separators = { " ", "  ", "\t", "\n", "\r\n", " \t " };
    private static readonly BigInteger IntMin = new BigInteger(int.MinValue);
    private static readonly BigInteger IntMax = new BigInteger(int.MaxValue);
    private static readonly Pattern Integer = Pattern.Compile("[+-]?[0-9]+");


    private static string Normalise(string value, string whiteSpace)
    {
        if (whiteSpace.Equals("preserve"))
            return value;
        string replaced = value.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        if (whiteSpace.Equals("replace"))
            return replaced;
        StringBuilder sb = new StringBuilder();
        foreach (var part in replaced.JavaSplit(" "))
            if (part.Length != 0)
            {
                if (sb.Length != 0)
                    sb.Append(' ');
                sb.Append(part);
            }
        return sb.ToString();
    }

    /// <summary>
    /// Model property: a restriction of xs:string with a whiteSpace facet, a length or minLength and
    /// maxLength facet and optionally a pattern accepts a value exactly when its normalised form
    /// satisfies the length and the pattern.
    /// </summary>
    [TestMethod]
    public void TestWhiteSpaceFacet()
    {
        Generator<string> values = Generators.Strings("ab \t\n\r", 0, 8);
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Ints(0, WhiteSpace.Length - 1), Generators.Lists(Generators.Ints(0, 6), 3, 3), Generators.Ints(-1, Patterns.Length - 1), Generators.Lists(values, 1, 8), (whiteSpace, lengths, pattern, list) => {
                                                                          string whiteSpaceText = WhiteSpace[whiteSpace];
                                                                          int variant = lengths[0] % 2;
                                                                          int a = lengths[1];
                                                                          int b = Math.Max(a, lengths[2]);
                                                                          int patternCount = pattern;
                                                                          StringBuilder facets = new StringBuilder("<xs:whiteSpace value=\"").Append(whiteSpaceText)
                                                                                                                                                                                                                                .Append("\"/>");
                                                                          if (variant == 0)
                                                                              facets.Append("<xs:length value=\"").Append(a).Append("\"/>");
                                                                          else
                                                                              facets.Append("<xs:minLength value=\"")
                                                                                            .Append(a)
                                                                                            .Append("\"/><xs:maxLength value=\"")
                                                                                            .Append(b)
                                                                                            .Append("\"/>");
                                                                          Pattern? javaPattern = null;
                                                                          if (patternCount >= 0)
                                                                          {
                                                                              facets.Append("<xs:pattern value=\"")
                                                                                            .Append(Patterns[patternCount][0])
                                                                                            .Append("\"/>");
                                                                              javaPattern = Pattern.Compile(Patterns[patternCount][1]);
                                                                          }
                                                                          foreach (var version in Enum.GetValues<XsdVersion>())
                                                                          {
                                                                              XsdSimpleType? type = XsdPropertyTestHelper.CompileRestriction("string", facets.ToString(), version);
                                                                              Assert.IsNotNull(type, facets.ToString());
                                                                              foreach (var value in list)
                                                                              {
                                                                                  string normalised = Normalise(value, whiteSpaceText);
                                                                                  int lengthCount = normalised.Length;
                                                                                  bool lengthFlag = variant == 0 ? lengthCount == a
                                                                                      : lengthCount >= a && lengthCount <= b;
                                                                                  bool expected = lengthFlag &&
                                                                                      (javaPattern == null ||
                                                                                      javaPattern.Matcher(normalised).Matches());
                                                                                  Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(type, value, version)), facets +
                                                                                      " '" +
                                                                                      value.Replace("\n", "\\n")
                                                                                                                          .Replace("\r", "\\r")
                                                                                                                          .Replace("\t", "\\t") +
                                                                                                                              "' (" +
                                                                                                                              version.ID +
                                                                                                                              ")");
                                                                              }
                                                                          }
                                                                      });
    }


    private static List<string> Items(string value)
    {
        List<string> ret = new();
        foreach (var item in value.JavaSplit("[ \\t\\n\\r]+"))
            if (item.Length != 0)
                ret.Add(item);
        return ret;
    }


    private static BigInteger? IntValueImpl(string item)
    {
        if (!Integer.Matcher(item).Matches())
            return null;
        BigInteger ret = BigInteger.Parse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return ret.CompareTo(IntMin) >= 0 && ret.CompareTo(IntMax) <= 0 ? ret : null;
    }


    private static List<BigInteger>? ListValue(string value)
    {
        List<BigInteger> ret = new();
        foreach (var itemText in Items(value))
        {
            BigInteger? item = IntValueImpl(itemText);
            if (item == null)
                return null;
            ret.Add(item.Value);
        }
        return ret;
    }


    private static Generator<string> ListsImpl()
    {
        return Generators.Lists(Generators.Ints(0, ListItems.Length - 1), 0, 4)
                                          .FlatMap(items => Generators.Lists(Generators.Ints(0, Separators.Length - 1), items.Count + 1, items.Count + 1)
                                                                                                      .FlatMap(separators => Generators.Booleans().Map(edges => {
                                                                                                          StringBuilder sb = new StringBuilder();
                                                                                                          if (edges)
                                                                                                              sb.Append(Separators[separators[0]]);
                                                                                                          for (int i = 0; i < items.Count; ++i)
                                                                                                          {
                                                                                                              if (i > 0)
                                                                                                                  sb.Append(Separators[separators[i]]);
                                                                                                              sb.Append(ListItems[items[i]]);
                                                                                                          }
                                                                                                          if (edges)
                                                                                                              sb.Append(Separators[separators[items.Count]
                                                                                                                                                                                  ]);
                                                                                                          return sb.ToString();
                                                                                                      })));
    }

    /// <summary>
    /// Model property for a list of xs:int restricted by length facets or an enumeration: a lexical is
    /// accepted exactly when every whitespace separated item is an xs:int and the number of items
    /// satisfies the length facets, or the item values equal those of an enumerated list one by one.
    /// An enumeration value that is no valid list is a schema error.
    /// </summary>
    [TestMethod]
    public void TestListFacets()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Ints(0, 2), Generators.Lists(Generators.Ints(0, 4), 2, 2), Generators.Lists(ListsImpl(), 1, 2), Generators.Lists(ListsImpl(), 1, 8), (variant, lengths, enums, values) => {
                                                                          int variantCount = variant;
                                                                          int a = lengths[0];
                                                                          int b = Math.Max(a, lengths[1]);
                                                                          StringBuilder facets = new StringBuilder();
                                                                          List<List<BigInteger>> enumValues = new();
                                                                          bool enumValid = true;
                                                                          switch (variantCount)
                                                                          {
                                                                              case 0 : facets.Append("<xs:length value=\"").Append(a).Append("\"/>");
break;
                                                                              case 1 : facets.Append("<xs:minLength value=\"")
                                                                                                                .Append(a)
                                                                                                                .Append("\"/><xs:maxLength value=\"")
                                                                                                                .Append(b)
                                                                                                                .Append("\"/>");
break;
                                                                              default :
                                                                              {
                                                                                  foreach (string @enum in enums)
                                                                                  {
                                                                                      facets.Append("<xs:enumeration value=\"")
                                                                                                    .Append(XsdPropertyTestHelper.Escape(@enum))
                                                                                                    .Append("\"/>");
                                                                                      List<BigInteger>? enumValue = ListValue(@enum);
                                                                                      if (enumValue == null)
                                                                                          enumValid = false;
                                                                                      else
                                                                                          enumValues.Add(enumValue);
                                                                                  }
                                                                              }
break;
                                                                          }
                                                                          string schema = XsdPropertyTestHelper.SchemaStart +
                                                                              "<xs:simpleType name=\"l\"><xs:list itemType=\"xs:int\"/></xs:simpleType>" +
                                                                              "<xs:simpleType name=\"t\"><xs:restriction base=\"l\">" +
                                                                              facets +
                                                                              "</xs:restriction></xs:simpleType>" +
                                                                              XsdPropertyTestHelper.SchemaEnd;
                                                                          XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
                                                                          Assert.AreEqual((enumValid), (schemas != null), schema);
                                                                          if (schemas != null)
                                                                              foreach (var valueText in values)
                                                                              {
                                                                                  List<BigInteger>? value = ListValue(valueText);
                                                                                  bool expected;
                                                                                  if (value == null)
                                                                                      expected = false;
                                                                                  else
                                                                                      expected = (variantCount) switch
                                                                                      {
                                                                                          0 => value.Count == a, 1 => value.Count >= a && value.Count <= b, _ => enumValues.Any(e => e.SequenceEqual(value)), };
                                                                                  for (int i = 0; i < 2; ++i)
                                                                                  {
                                                                                      XsdVersion version = i == 0 ? XsdVersion.V10 : XsdVersion.V11;
                                                                                      Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(XsdPropertyTestHelper.GetType(schemas[i]), valueText, version)), facets +
                                                                                          " '" +
                                                                                          valueText.Replace("\n", "\\n")
                                                                                                                              .Replace("\r", "\\r")
                                                                                                                              .Replace("\t", "\\t") +
                                                                                                                                  "' (" +
                                                                                                                                  version.ID +
                                                                                                                                  ")");
                                                                                  }
                                                                              }
                                                                      });
    }

    /// <summary>
    /// Model property for a list of a restricted item type: the item type's facets apply to every
    /// item, the list's length facet to the number of items. The item type is xs:int with maxInclusive
    /// 5.
    /// </summary>
    [TestMethod]
    public void TestListOfRestrictedItems()
    {
        new PropertyChecker().SetTries(200)
                                                    .ForAll(Generators.Ints(0, 4), Generators.Lists(ListsImpl(), 1, 8), (length, values) => {
                                                        int lengthCount = length;
                                                        string schema = XsdPropertyTestHelper.SchemaStart +
                                                            "<xs:simpleType name=\"i\"><xs:restriction base=\"xs:int\">" +
                                                            "<xs:maxInclusive value=\"5\"/></xs:restriction></xs:simpleType>" +
                                                            "<xs:simpleType name=\"t\"><xs:restriction><xs:simpleType>" +
                                                            "<xs:list itemType=\"i\"/></xs:simpleType>" +
                                                            "<xs:maxLength value=\"" +
                                                            lengthCount +
                                                            "\"/></xs:restriction></xs:simpleType>" +
                                                            XsdPropertyTestHelper.SchemaEnd;
                                                        XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
                                                        Assert.IsNotNull(schemas, schema);
                                                        foreach (var valueText in values)
                                                        {
                                                            List<BigInteger>? value = ListValue(valueText);
                                                            bool expected = value != null &&
                                                                value.Count <= lengthCount &&
                                                                !value.Any(x => x.CompareTo(new BigInteger(5)) > 0);
                                                            for (int i = 0; i < 2; ++i)
                                                            {
                                                                XsdVersion version = i == 0 ? XsdVersion.V10 : XsdVersion.V11;
                                                                Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(XsdPropertyTestHelper.GetType(schemas[i]), valueText, version)), "maxLength " +
                                                                    lengthCount +
                                                                    " '" +
                                                                    valueText.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") +
                                                                    "' (" +
                                                                    version.ID +
                                                                    ")");
                                                            }
                                                        }
                                                    });
    }
}
