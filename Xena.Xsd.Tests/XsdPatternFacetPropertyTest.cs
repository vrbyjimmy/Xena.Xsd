// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the pattern facet (XML Schema 1.1 Part 2, section 4.3.4 and appendix
/// G, regular expressions): generated XSD regular expressions are translated by hand into
/// <code>java.util.regex</code> and every generated string must be accepted exactly when the
/// translation matches the whole string. The translation spells out the XSD rules: the expression is
/// implicitly anchored, <code>^</code> and <code>$</code> are ordinary characters, <code>.</code>
/// excludes only line feed and carriage return, <code>\s</code> is the four XML whitespace
/// characters, <code>\d</code> is <code>\p{Nd}</code>, <code>\i</code> and <code>\c</code> follow the
/// NameStartChar and NameChar productions of XML 1.0 fifth edition, <code>\w</code> excludes
/// punctuation, separators and other characters, and character class subtraction is an
/// intersection with the complement. Several patterns in one derivation step are alternatives,
/// patterns of different steps must all match. Arbitrary pattern strings are only ever accepted or
/// refused as schema error.
/// </summary>
[TestClass]
public sealed class XsdPatternFacetPropertyTest
{
    /// <summary>NameStartChar of XML 1.0 fifth edition as a Java character class body</summary>
    private static readonly string JavaNameStart = ":A-Z_a-z\\x{C0}-\\x{D6}\\x{D8}-\\x{F6}\\x{F8}-\\x{2FF}\\x{370}-\\x{37D}" +
        "\\x{37F}-\\x{1FFF}\\x{200C}-\\x{200D}\\x{2070}-\\x{218F}\\x{2C00}-\\x{2FEF}" +
        "\\x{3001}-\\x{D7FF}\\x{F900}-\\x{FDCF}\\x{FDF0}-\\x{FFFD}\\x{10000}-\\x{EFFFF}";
    /// <summary>NameChar of XML 1.0 fifth edition as a Java character class body</summary>
    private static readonly string JavaNameChar = JavaNameStart + "\\-.0-9\\x{B7}\\x{300}-\\x{36F}\\x{203F}-\\x{2040}";

    /// <summary>
    /// The characters of the test strings: letters, digits (also a non-ASCII one), name characters,
    /// the regular expression metacharacters, the XML whitespace characters, punctuation, a format
    /// character and a non-BMP character.
    /// </summary>
    private static readonly int[] Alphabet = { 'a',
        'b',
        'z',
        'A',
        0xC4,
        '0',
        '5',
        0x663,
        '_',
        ':',
        '-',
        '.',
        '^',
        '$',
        ' ',
        '\t',
        '\n',
        '\r',
        0xE9,
        0xB7,
        0x300,
        0x1F600,
        '!',
        '#',
        0xAD,
        '[',
        ']',
        '\\',
        '|',
        '?',
        '*',
        '+',
        '(',
        ')',
        '{',
        '}' };

    /// <summary>
    /// Characters whose name character classification differs between XML 1.0 fifth edition and the
    /// earlier editions that XSD 1.0 refers to (<code>\i</code> and <code>\c</code>).
    /// </summary>
    private static readonly int[] EditionDependent = { 0x663, 0x1F600 };

    /// <summary>Characters written as themselves outside a character class</summary>
    private static readonly int[] PlainLiterals = { 'a', 'b', 'z', 'A', 0xC4, '0', '5', '_', ':', '^', '$', ' ', 0xE9, 0xB7, 0x1F600, '!', '#' };
    /// <summary>Characters written with a single character escape</summary>
    private static readonly char[] Escaped = { '.', '?', '*', '+', '(', ')', '{', '}', '|', '[', ']', '\\', '-', '^' };
    /// <summary>Characters written as themselves inside a character class</summary>
    private static readonly int[] ClassLiterals = { 'a', 'b', 'z', 'A', '0', '5', '_', ':', '$', ' ', 0xE9, 0xB7, 0x1F600, '!' };
    /// <summary>Ranges inside a character class</summary>
    private static readonly string[][] Ranges = [ [ "a", "c" ], [ "0", "5" ], [ "A", "Z" ], [ "À", "ÿ" ], [ "#", "." ] ];

    /// <summary>
    /// The multi-character escapes: XSD form, Java form usable inside and outside a character class,
    /// whether it is a name character class.
    /// </summary>
    private static readonly string[][] MultiEscapes = [ [ "\\d", "\\p{Nd}", "" ],
                                                                                                            [ "\\D", "\\P{Nd}", "" ],
                                                                                                            [ "\\s", "[\\x{20}\\x{9}\\x{A}\\x{D}]", "" ],
                                                                                                            [ "\\S", "[^\\x{20}\\x{9}\\x{A}\\x{D}]", "" ],
                                                                                                            [ "\\i", "[" + JavaNameStart + "]", "n" ],
                                                                                                            [ "\\I", "[^" + JavaNameStart + "]", "n" ],
                                                                                                            [ "\\c", "[" + JavaNameChar + "]", "n" ],
                                                                                                            [ "\\C", "[^" + JavaNameChar + "]", "n" ],
                                                                                                            [ "\\w", "[^\\p{P}\\p{Z}\\p{C}]", "" ],
                                                                                                            [ "\\W", "[\\p{P}\\p{Z}\\p{C}]", "" ],
                                                                                                            [ "\\p{Lu}", "\\p{Lu}", "" ],
                                                                                                            [ "\\p{L}", "\\p{L}", "" ],
                                                                                                            [ "\\P{L}", "\\P{L}", "" ],
                                                                                                            [ "\\p{N}", "\\p{N}", "" ],
                                                                                                            [ "\\p{Mn}", "\\p{Mn}", "" ] ];

    /// <summary>The maximum nesting of groups and character class subtractions</summary>
    private const int MaxDepth = 3;

    /// <summary>
    /// A generated regular expression: the XSD form, the Java form (to be matched against the whole
    /// string) and whether it uses <code>\i</code>, <code>\I</code>, <code>\c</code> or <code>\C</code>.
    /// </summary>
    private sealed record Regex(string Xsd, string Java, bool NameClasses)
    {}

    /// <summary>A generated regular expression with the strings to test it on.</summary>
    private sealed record RegexCase(Regex Regex, List<string> Values)
    {}

    private static string JavaChar(int codePoint)
    {
        return "\\x{" + codePoint.ToString("x", CultureInfo.InvariantCulture) + "}";
    }

    private static int DrawImpl(ChoiceSequence choices, int maxInclusive)
    {
        return (int)choices.Draw(maxInclusive);
    }

    /// <summary>
    /// Draw the items of a character class group (without brackets): XSD form, Java form (to be
    /// placed inside brackets) and the name class flag.
    /// </summary>
    private static Regex DrawClassItems(ChoiceSequence choices)
    {
        StringBuilder xsd = new StringBuilder();
        StringBuilder java = new StringBuilder();
        bool name = false;
        int itemsCount = 1 + DrawImpl(choices, 2);
        for (int i = 0; i < itemsCount; ++i)
            switch (DrawImpl(choices, 3))
            {
                case 0 :
                {
                    int c = ClassLiterals[DrawImpl(choices, ClassLiterals.Length - 1)];
                    xsd.AppendCodePoint(c);
                    java.Append(JavaChar(c));
                }
break;
                case 1 :
                {
                    string[] range = Ranges[DrawImpl(choices, Ranges.Length - 1)];
                    xsd.Append(range[0]).Append('-').Append(range[1]);
                    java.Append(JavaChar(range[0].CodePointAt(0))).Append('-').Append(JavaChar(range[1].CodePointAt(0)));
                }
break;
                case 2 :
                {
                    char c = Escaped[DrawImpl(choices, Escaped.Length - 1)];
                    xsd.Append('\\').Append(c);
                    java.Append(JavaChar(c));
                }
break;
                default :
                {
                    string[] escape = MultiEscapes[DrawImpl(choices, MultiEscapes.Length - 1)];
                    xsd.Append(escape[0]);
                    java.Append(escape[1]);
                    name |= escape[2].Length != 0;
                }
break;
            }
        return new Regex(xsd.ToString(), java.ToString(), name);
    }

    /// <summary>
    /// Draw a character class expression with brackets: positive or negative group, possibly with a
    /// subtraction. The Java form is a complete bracket expression.
    /// </summary>
    private static Regex DrawClass(ChoiceSequence choices, int depth)
    {
        bool negative = DrawImpl(choices, 2) == 2;
        Regex items = DrawClassItems(choices);
        string javaGroup = (negative ? "[^" : "[") + items.Java + "]";
        if (depth < MaxDepth && DrawImpl(choices, 2) == 2)
        {
            Regex sub = DrawClass(choices, depth + 1);
            return new Regex((negative ? "[^" : "[") + items.Xsd + "-" + sub.Xsd + "]", "[" + javaGroup + "&&[^" + sub.Java + "]]", items.NameClasses || sub.NameClasses);
        }
        return new Regex((negative ? "[^" : "[") + items.Xsd + "]", javaGroup, items.NameClasses);
    }

    /// <summary>Draw an atom: a character, an escape, a wildcard, a character class or a group.</summary>
    private static Regex DrawAtom(ChoiceSequence choices, int depth)
    {
        switch (DrawImpl(choices, depth < MaxDepth ? 5 : 4))
        {
            case 0:
            {
                int c = PlainLiterals[DrawImpl(choices, PlainLiterals.Length - 1)];
                return new Regex(new string(char.ConvertFromUtf32(c)), JavaChar(c), false);
            }
            case 1:
            {
                char c = Escaped[DrawImpl(choices, Escaped.Length - 1)];
                return new Regex("\\" + c, JavaChar(c), false);
            }
            case 2:
            {
                // The single character escapes of the whitespace characters, or the wildcard
                switch (DrawImpl(choices, 3))
                {
                    case 0:
                        return new Regex("\\n", JavaChar('\n'), false);
                    case 1:
                        return new Regex("\\t", JavaChar('\t'), false);
                    case 2:
                        return new Regex("\\r", JavaChar('\r'), false);
                    default:
                        return new Regex(".", "[^\\x{A}\\x{D}]", false);
                }
            }
            case 3:
            {
                string[] escape = MultiEscapes[DrawImpl(choices, MultiEscapes.Length - 1)];
                return new Regex(escape[0], escape[1], escape[2].Length != 0);
            }
            case 4:
                return DrawClass(choices, depth + 1);
            default:
            {
                Regex inner = DrawRegex(choices, depth + 1);
                return new Regex("(" + inner.Xsd + ")", "(?:" + inner.Java + ")", inner.NameClasses);
            }
        }
    }

    /// <summary>Draw a quantifier, the same text in XSD and Java.</summary>
    private static string DrawQuantifier(ChoiceSequence choices)
    {
        switch (DrawImpl(choices, 6))
        {
            case 0:
                return "";
            case 1:
                return "?";
            case 2:
                return "*";
            case 3:
                return "+";
            case 4:
                return "{" + DrawImpl(choices, 2) + "}";
            case 5:
            {
                int min = DrawImpl(choices, 2);
                return "{" + min + "," + (min + DrawImpl(choices, 2)) + "}";
            }
            default:
                return "{" + DrawImpl(choices, 2) + ",}";
        }
    }

    /// <summary>Draw a regular expression: branches of quantified atoms.</summary>
    private static Regex DrawRegex(ChoiceSequence choices, int depth)
    {
        StringBuilder xsd = new StringBuilder();
        StringBuilder java = new StringBuilder();
        bool name = false;
        int branches = 1 + DrawImpl(choices, 2);
        for (int branch = 0; branch < branches; ++branch)
        {
            if (branch > 0)
            {
                xsd.Append('|');
                java.Append('|');
            }
            int pieces = DrawImpl(choices, 3);
            for (int i = 0; i < pieces; ++i)
            {
                Regex atom = DrawAtom(choices, depth);
                string quantifier = DrawQuantifier(choices);
                xsd.Append(atom.Xsd).Append(quantifier);
                // The Java form is grouped so that the quantifier applies to the whole atom
                java.Append("(?:").Append(atom.Java).Append(')').Append(quantifier);
                name |= atom.NameClasses;
            }
        }
        return new Regex(xsd.ToString(), java.ToString(), name);
    }

    private static Generator<Regex> Regexes()
    {
        return choices => DrawRegex(choices, 0);
    }

    private static Generator<string> Strings()
    {
        return Generators.Lists(Generators.Ints(0, Alphabet.Length - 1), 0, 6).Map(indexes => {
            StringBuilder sb = new StringBuilder();
            foreach (var index in indexes)
                sb.AppendCodePoint(Alphabet[index]);
            return sb.ToString();
        });
    }


    private static Generator<string> MatchingStrings(Pattern pattern)
    {
        return choices => {
            StringBuilder sb = new StringBuilder();
            int length = DrawImpl(choices, 5);
            for (int i = 0; i < length; ++i)
            {
                List<int> candidates = new();
                foreach (var c in Alphabet)
                {
                    string next = sb.ToString() + char.ConvertFromUtf32(c);
                    Matcher matcher = pattern.Matcher(next);
                    if (matcher.Matches() || matcher.HitEnd())
                        candidates.Add((c));
                }
                if (candidates.Count == 0)
                    break;
                sb.AppendCodePoint(candidates[DrawImpl(choices, candidates.Count - 1)]);
            }
            return sb.ToString();
        };
    }

    private static bool ContainsEditionDependent(string s)
    {
        foreach (var c in EditionDependent)
            if (s.IndexOf(new string(char.ConvertFromUtf32(c)), StringComparison.Ordinal) >= 0)
                return true;
        return false;
    }

    private static string PatternFacet(Regex regex)
    {
        return "<xs:pattern value=\"" + XsdPropertyTestHelper.Escape(regex.Xsd) + "\"/>";
    }

    /// <summary>
    /// Check a string against the type of each version and the expected verdict. Under XSD 1.0 a
    /// pattern with name classes is not checked against characters whose classification depends on
    /// the XML edition.
    /// </summary>
    private static void Check(XsdSimpleType[] types, bool nameClasses, string message, bool expected, string value)
    {
        if (!nameClasses || !ContainsEditionDependent(value))
            Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(types[0], value, XsdVersion.V10)), message + " (1.0)");
        Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidValue(types[1], value, XsdVersion.V11)), message + " (1.1)");
    }

    /// <summary>
    /// Model property: a restriction of xs:string with one generated pattern accepts a string exactly
    /// when the hand translation into <code>java.util.regex</code> matches all of it. The strings are
    /// random strings over the alphabet and strings built to match.
    /// </summary>
    [TestMethod]
    public void TestPatternMatchesTranslation()
    {
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Regexes().FlatMap(regex => {
                                                        Pattern pattern = Pattern.Compile(regex.Java);
                                                        return Generators.Lists(Generators.OneOf(Strings(), MatchingStrings(pattern)), 1, 8)
                                                                                          .Map(values => new RegexCase(regex, values));
                                                    }), @case => {
                                                        Regex regex = @case.Regex;
                                                        List<string> values = @case.Values;
                                                        Pattern pattern = Pattern.Compile(regex.Java);
                                                        string facets = PatternFacet(regex);
                                                        XsdSimpleType? type10 = XsdPropertyTestHelper.CompileRestriction("string", facets, XsdVersion.V10);
                                                        XsdSimpleType? type11 = XsdPropertyTestHelper.CompileRestriction("string", facets, XsdVersion.V11);
                                                        Assert.IsNotNull(type10, regex.Xsd + " must compile under 1.0");
                                                        Assert.IsNotNull(type11, regex.Xsd + " must compile under 1.1");
                                                        XsdSimpleType[] types = { type10, type11 };
                                                        foreach (var value in values)
                                                            Check(types, regex.NameClasses, "/" + regex.Xsd + "/ ~ /" + regex.Java + "/ on '" + value + "'", pattern.Matcher(value).Matches(), value);
                                                    });
    }

    /// <summary>
    /// Model property for the combination of patterns (XML Schema 1.1 Part 2, section 4.3.4.3):
    /// patterns in the same derivation step are alternatives, a pattern of a derived type must hold
    /// together with the one of its base type.
    /// </summary>
    [TestMethod]
    public void TestPatternCombination()
    {
        new PropertyChecker().SetTries(200)
                                                    .ForAll(Regexes(), Regexes(), Generators.Booleans(), Generators.Lists(Strings(), 1, 8), (regex1, regex2, sameStep, values) => {
                                                                          bool sameStepFlag = sameStep;
                                                                          string schema;
                                                                          if (sameStepFlag)
                                                                              schema = XsdPropertyTestHelper.SchemaStart +
                                                                                  "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:string\">" +
                                                                                  PatternFacet(regex1) +
                                                                                  PatternFacet(regex2) +
                                                                                  "</xs:restriction></xs:simpleType>" +
                                                                                  XsdPropertyTestHelper.SchemaEnd;
                                                                          else
                                                                              schema = XsdPropertyTestHelper.SchemaStart +
                                                                              "<xs:simpleType name=\"b\"><xs:restriction base=\"xs:string\">" +
                                                                              PatternFacet(regex1) +
                                                                              "</xs:restriction></xs:simpleType>" +
                                                                              "<xs:simpleType name=\"t\"><xs:restriction base=\"b\">" +
                                                                              PatternFacet(regex2) +
                                                                              "</xs:restriction></xs:simpleType>" +
                                                                              XsdPropertyTestHelper.SchemaEnd;
                                                                          XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
                                                                          Assert.IsNotNull(schemas, schema);
                                                                          XsdSimpleType[] types = { XsdPropertyTestHelper.GetType(schemas[0]), XsdPropertyTestHelper.GetType(schemas[1]) };
                                                                          Pattern pattern1 = Pattern.Compile(regex1.Java);
                                                                          Pattern pattern2 = Pattern.Compile(regex2.Java);
                                                                          foreach (var value in values)
                                                                          {
                                                                              bool match1 = pattern1.Matcher(value).Matches();
                                                                              bool match2 = pattern2.Matcher(value).Matches();
                                                                              Check(types, regex1.NameClasses || regex2.NameClasses, (sameStepFlag ? "same step " : "derived ") +
                                                                                  "/" +
                                                                                  regex1.Xsd +
                                                                                  "/ /" +
                                                                                  regex2.Xsd +
                                                                                  "/ on '" +
                                                                                  value +
                                                                                  "'", sameStepFlag ? match1 || match2 : match1 && match2, value);
                                                                          }
                                                                      });
    }

    /// <summary>
    /// Robustness property: an arbitrary string of regular expression characters as pattern either
    /// compiles or is refused as schema error under each version, and a compiled pattern accepts or
    /// refuses any value without any other exception.
    /// </summary>
    [TestMethod]
    public void TestArbitraryPatternsOnlyFailAsSchemaError()
    {
        Generator<string> tokens = Generators.Of("a", "b", "-", "[", "]", "^", "$", "\\", "{", "}", ",", "1", "(", ")", "|", "?", "*", "+", ".", "\\p{", "\\P{", "Is", "L", "Lu", "BasicLatin", "\\d", "\\i", "\\c", "-[", "😀", "\uD83D", "&", "#");
        new PropertyChecker().SetTries(500)
                                                    .ForAll(Generators.Lists(tokens, 0, 12), Generators.Lists(Strings(), 1, 4), (patternTokens, values) => {
                                                                          string patternText = string.Join("", patternTokens);
                                                                          foreach (var version in Enum.GetValues<XsdVersion>())
                                                                          {
                                                                              XsdSimpleType? type = XsdPropertyTestHelper.CompileRestriction("string", "<xs:pattern value=\"" +
                                                                                  XsdPropertyTestHelper.Escape(patternText) +
                                                                                  "\"/>", version);
                                                                              if (type != null)
                                                                                  foreach (var value in values)
                                                                                      XsdPropertyTestHelper.IsValidValue(type, value, version);
                                                                          }
                                                                      });
    }
}
