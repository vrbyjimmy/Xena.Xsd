// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Ops;

namespace Xena.Xsd.Tests;

/// <summary>
/// The hand-written scanners (go-xslt <code>lexscan_test.go</code> and
/// <code>lexical_large_test.go</code>) against the regular expressions they replace.
/// </summary>
[TestClass]
public sealed class XsdLexScanTest
{
    private static readonly Pattern ReInteger = Pattern.Compile("[+-]?[0-9]+");
    private static readonly Pattern ReDecimal = Pattern.Compile("[+-]?([0-9]+\\.?[0-9]*|\\.[0-9]+)");
    private static readonly Pattern ReHex = Pattern.Compile("([0-9A-Fa-f]{2})*");
    private static readonly Pattern ReBase64 = Pattern.Compile("((([A-Za-z0-9+/] ?){4})*(([A-Za-z0-9+/] ?){3}[A-Za-z0-9+/]|" +
        "([A-Za-z0-9+/] ?){2}[AEIMQUYcgkosw048] ?=|" +
        "[A-Za-z0-9+/] ?[AQgw] ?= ?=))?");
    private static readonly Pattern ReWsRun = Pattern.Compile("[ \\t\\r\\n]+");

    private static void Check(string value)
    {
        Assert.IsTrue(ReInteger.Matcher(value).Matches() == XsdLexScan.IsIntegerLex(value), "isIntegerLex '" + value + "'");
        Assert.IsTrue(ReDecimal.Matcher(value).Matches() == XsdLexScan.IsDecimalLex(value), "isDecimalLex '" + value + "'");
        Assert.IsTrue(XsdLexical.IsNCName(value) == XsdLexScan.IsNCNameLex(value), "isNCNameLex '" + value + "'");
    }

    private static void Generate(string prefix, int left, string[] alphabet, Action<string> check)
    {
        check(prefix);
        if (left == 0)
            return;
        foreach (var part in alphabet)
            Generate(prefix + part, left - 1, alphabet, check);
    }

    [TestMethod]

    public void TestIntegerDecimalNCName()
    {
        string[] alphabet = { "+",
            "-",
            "0",
            "7",
            "9",
            ".",
            "a",
            "Z",
            "_",
            ":",
            " ",
            "\n",
            "e",
            "\u00b7",
            "\u00e9",
            "\u0300",
            "\ud835\udc00",
            "x1" };
        Generate("", 4, alphabet, XsdLexScanTest.Check);
        Random random = new Random(1);
        for (int i = 0; i < 200_000; i++)
        {
            int n = random.Next(12);
            StringBuilder sb = new StringBuilder();
            for (int j = 0; j < n; j++)
                sb.Append(alphabet[random.Next(alphabet.Length)]);
            Check(sb.ToString());
        }
    }

    private static string Wrap(string value, int width)
    {
        StringBuilder sb = new StringBuilder();
        string s = value;
        while (s.Length > width)
        {
            sb.Append(s, 0, width).Append("\r\n");
            s = s[width..];
        }
        return sb.Append(s).ToString();
    }

    [TestMethod]

    public void TestHexAndBase64()
    {
        string[] examples = { "",
            " ",
            "  ",
            "=",
            "==",
            "A",
            "AA",
            "AAA",
            "AAAA",
            "AAAA ",
            " AAAA",
            "AAAA  AAAA",
            "A A A A",
            "A A A A ",
            "AQ==",
            "AQ= =",
            "AQ = =",
            "A Q = =",
            "AQ== ",
            "AB==",
            "AAE=",
            "AAB=",
            "AAE= ",
            "AAE =",
            "AA=A",
            "A===",
            "====",
            "AAAAAQ==",
            "AQ==AAAA",
            "AAA=AAAA",
            "AAAA\tAAAA",
            "AAAA\nAAAA",
            "AAA!",
            "AAA\u00e9",
            "+/+/",
            "-_-_",
            "AAAAA",
            "AAAAAA==",
            "AAAAAAA=",
            "AQ=",
            "00",
            "0",
            "0g",
            "aF",
            "a F",
            "0123456789abcdefABCDEF",
            "abc",
            " 00",
            "00 " };
        foreach (var value in examples)
        {
            Assert.IsTrue(ReBase64.Matcher(value).Matches() == XsdLexScan.IsBase64BinaryLex(value), "base64Binary '" + value + "'");
            Assert.IsTrue(ReHex.Matcher(value).Matches() == XsdLexScan.IsHexBinaryLex(value), "hexBinary '" + value + "'");
        }
        Generate("", 8, "AEB= \t!".JavaSplit(""), s => Assert.IsTrue(ReBase64.Matcher(s).Matches() == XsdLexScan.IsBase64BinaryLex(s), "base64Binary '" + s + "'"));
        Generate("", 7, "0aFg ".JavaSplit(""), s => Assert.IsTrue(ReHex.Matcher(s).Matches() == XsdLexScan.IsHexBinaryLex(s), "hexBinary '" + s + "'"));
        // Real encodings of every length, plain and wrapped
        Random random = new Random(2);
        for (int n = 0; n < 200; n++)
        {
            byte[] raw = new byte[n];
            random.NextBytes(raw);
            string encoded = Convert.ToBase64String(raw);
            foreach (var value in new string[] { encoded, Wrap(encoded, 5) })
                foreach (var candidate in new string[] { value, XsdWhiteSpace.CollapseText(value) })
                    Assert.IsTrue(ReBase64.Matcher(candidate).Matches() == XsdLexScan.IsBase64BinaryLex(candidate), "base64Binary '" + candidate + "'");
        }
    }

    [TestMethod]

    public void TestCollapse()
    {
        Action<string> check = s => Assert.AreEqual(s.ReplaceAll("[ \t\r\n]+", " ").ReplaceAll("^ +| +$", ""), XsdWhiteSpace.CollapseText(s), "collapse '" + s + "'");
        foreach (var s in new string[] { "", " ", "\t", "a", " a", "a ", " a ", "a b", "a  b", "a\tb", "a\r\nb", "\n\na b\t\t", "a \t b", "\u00e9  \u00fc", "a\u000bb" })
            check(s);
        Generate("", 7, "ab \t\r\n".JavaSplit(""), check);
        // XSD whitespace is #x20 #x9 #xD #xA only: other Unicode spaces survive,
        // also at the ends
        Assert.AreEqual("\u00a0x\u00a0", XsdWhiteSpace.Apply("collapse", "\u00a0x\u00a0"));
    }
}
