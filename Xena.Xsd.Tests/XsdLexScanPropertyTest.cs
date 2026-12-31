// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Ops;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the hand-written lexical scanners of XsdLexScan. Each scanner
/// claims to accept exactly the language of a regular expression of XML Schema 1.1 Part 2, so the
/// reference is that expression, written down from the specification.
/// </summary>
[TestClass]
public sealed class XsdLexScanPropertyTest
{
    private const string B64Char = "[A-Za-z0-9+/]";
    private static readonly string B64 = B64Char + " ?";

    /// <summary>
    /// XSD 1.1 Part 2, section 3.3.16.1: <code>Base64Binary ::= (B64quad* B64final)?</code> with
    /// <code>B64final ::= B64finalquad | Padded16 | Padded8</code>.
    /// </summary>
    private static readonly Pattern Base64Grammar = Pattern.Compile("(?:(?:" +
        B64 +
        "){4})*(?:" +
        B64 +
        B64 +
        B64 +
        B64Char +
        "|" +
        B64 +
        B64 +
        "[AEIMQUYcgkosw048] ?=" +
        "|" +
        B64 +
        "[AQgw] ?= ?=)|");
    private static readonly Pattern HexGrammar = Pattern.Compile("(?:[0-9A-Fa-f]{2})*");
    private static readonly Pattern IntegerGrammar = Pattern.Compile("[+-]?[0-9]+");
    private static readonly Pattern DecimalGrammar = Pattern.Compile("[+-]?(?:[0-9]+(?:\\.[0-9]*)?|\\.[0-9]+)");

    /// <summary>
    /// Characters that decide the base64 grammar: the B04 and B16 characters, other base64 characters,
    /// padding, space, a tab and characters outside the ASCII lookup table.
    /// </summary>
    private const string Base64Alphabet = "AQgwEcB+/z9= \tÁŁ";


    private static Generator<string> Base64Candidates()
    {
        return Generators.OneOf(Generators.Strings(Base64Alphabet, 0, 16), Generators.Strings("AQgwE=", 0, 12), Generators.Strings("AQgwE= ", 0, 12));
    }


    private static Generator<string> SpacedBase64()
    {
        return Generators.ByteArrays(0, 40).FlatMap(bytes => {
            string encoded = Convert.ToBase64String(bytes);
            return Generators.Lists(Generators.Booleans(), encoded.Length, encoded.Length).Map(spaces => {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < encoded.Length; i++)
                {
                    sb.Append(encoded[i]);
                    if (i < encoded.Length - 1 && spaces[i])
                        sb.Append(' ');
                }
                return sb.ToString();
            });
        });
    }

    /// <summary>
    /// The canonical reading of the base64 grammar: without spaces the value must be exactly what the
    /// JDK encoder produces for the bytes it decodes to (that is, padded and with zero padding bits),
    /// and the spaces must be single ones between characters.
    /// </summary>
    private static bool IsCanonicalBase64(string value)
    {
        if (value.StartsWith(" ", StringComparison.Ordinal) || value.EndsWith(" ", StringComparison.Ordinal) || value.Contains("  "))
            return false;
        string stripped = value.Replace(" ", "");
        try
        {
            return Convert.ToBase64String(Convert.FromBase64String(stripped)).Equals(stripped);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Oracle property: the base64Binary scanner with its lookup table accepts a string exactly when
    /// the grammar of the specification does.
    /// </summary>
    [TestMethod]
    public void TestBase64MatchesGrammar()
    {
        new PropertyChecker().SetTries(3000)
                                                    .ForAll(Base64Candidates(), value => Assert.IsTrue(Base64Grammar.Matcher(value).Matches() == XsdLexScan
                                                        .IsBase64BinaryLex(value), value));
    }

    /// <summary>
    /// Second oracle: the base64Binary scanner accepts a string exactly when it is the canonical JDK
    /// encoding of some bytes with single spaces between characters.
    /// </summary>
    [TestMethod]
    public void TestBase64MatchesJdkCanonicalEncoding()
    {
        new PropertyChecker().SetTries(3000)
                                                    .ForAll(Base64Candidates(), value => Assert.IsTrue(IsCanonicalBase64(value) == XsdLexScan.IsBase64BinaryLex(value), value));
    }

    /// <summary>
    /// Every JDK encoding of arbitrary bytes, with or without single spaces between the characters, is
    /// in the lexical space; replacing one of its characters keeps it in there exactly when the result
    /// is still canonical.
    /// </summary>
    [TestMethod]
    public void TestBase64AcceptsEncodedBytes()
    {
        new PropertyChecker().ForAll(SpacedBase64(), Generators.Ints(0, 1000), Generators.Strings(Base64Alphabet, 1, 1), (value, pos, replacement) => {
                                                                          Assert.IsTrue(XsdLexScan.IsBase64BinaryLex(value), value);
                                                                          if (value.Length != 0)
                                                                          {
                                                                              int posCount = pos % value.Length;
                                                                              string mutated = value[0..posCount] +
                                                                                  replacement +
                                                                                  value[(posCount + 1)..];
                                                                              Assert.IsTrue(Base64Grammar.Matcher(mutated).Matches() == XsdLexScan
                                                                                  .IsBase64BinaryLex(mutated), mutated);
                                                                          }
                                                                      });
    }

    /// <summary>
    /// Oracle property for hexBinary: the scanner accepts exactly <code>([0-9A-Fa-f]{2})*</code>, and
    /// the JDK hex encoding of arbitrary bytes, upper or lower case, is always accepted.
    /// </summary>
    [TestMethod]
    public void TestHexBinary()
    {
        new PropertyChecker().SetTries(1000)
                                                    .ForAll(Generators.Strings("0aF9gG ٠", 0, 10), value => Assert.IsTrue(HexGrammar.Matcher(value).Matches() == XsdLexScan
                                                        .IsHexBinaryLex(value), value));
        new PropertyChecker().ForAll(Generators.ByteArrays(0, 64), bytes => {
            Assert.IsTrue(XsdLexScan.IsHexBinaryLex(JavaExtensions.Hex(bytes)));
            Assert.IsTrue(XsdLexScan.IsHexBinaryLex(Convert.ToHexString(bytes)));
        });
    }

    /// <summary>
    /// Oracle property for the integer and decimal scanners: they accept exactly
    /// <code>[+-]?[0-9]+</code> and <code>[+-]?([0-9]+(\.[0-9]*)?|\.[0-9]+)</code>; non-ASCII digits
    /// are no digits.
    /// </summary>
    [TestMethod]
    public void TestIntegerAndDecimal()
    {
        new PropertyChecker().SetTries(2000).ForAll(Generators.Strings("0+-.9 e٣", 0, 8), value => {
            Assert.IsTrue(IntegerGrammar.Matcher(value).Matches() == XsdLexScan.IsIntegerLex(value), value);
            Assert.IsTrue(DecimalGrammar.Matcher(value).Matches() == XsdLexScan.IsDecimalLex(value), value);
        });
    }

    /// <summary>
    /// Differential property: the ASCII fast path of the NCName scanner decides every string like the
    /// full XML name production.
    /// </summary>
    [TestMethod]
    public void TestNCNameFastPathMatchesFullProduction()
    {
        Generator<string> names = Generators.Strings("aZ_-.09:é·̀‿× \uD800", 0, 6);
        new PropertyChecker().SetTries(3000)
                                                    .ForAll(names, value => Assert.IsTrue(XsdLexical.IsNCName(value) == XsdLexScan.IsNCNameLex(value), value));
    }
}
