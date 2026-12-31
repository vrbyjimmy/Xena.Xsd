// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>The pattern facet: the XSD grammar check and the whole-value matcher.</summary>
[TestClass]
public sealed class XsdPatternTest
{
    private static bool IsValid(string pattern, XsdVersion version)
    {
        try
        {
            XsdPattern.ValidateSyntax(pattern, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    private static bool MatchesImpl(string pattern, string value)
    {
        return XsdPattern.Compile(pattern, XsdVersion.V11).Matches(value);
    }

    [TestMethod]

    public void TestGrammarBothVersions()
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            Assert.IsTrue(IsValid("a|b", version));
            Assert.IsTrue(IsValid("\\i\\c*", version));
            Assert.IsTrue(IsValid("[a-z-[aeiou]]+", version));
            Assert.IsTrue(IsValid("\\p{L}\\P{Nd}", version));
            Assert.IsTrue(IsValid("a{2,5}b{3}c{4,}", version));
            Assert.IsTrue(IsValid("\\|", version));
            Assert.IsTrue(IsValid("a||b", version));
            Assert.IsTrue(IsValid("[a-z-]", version));
            Assert.IsTrue(IsValid("^$", version));
            Assert.IsFalse(IsValid("a(b", version));
            Assert.IsFalse(IsValid("a)", version));
            Assert.IsFalse(IsValid("a*?", version));
            Assert.IsFalse(IsValid("a**", version));
            Assert.IsFalse(IsValid("*a", version));
            Assert.IsFalse(IsValid("(?:a)", version));
            Assert.IsFalse(IsValid("\\1", version));
            Assert.IsFalse(IsValid("\\b", version));
            Assert.IsFalse(IsValid("\\$", version));
            Assert.IsFalse(IsValid("a]", version));
            Assert.IsFalse(IsValid("a{2,1}", version));
            Assert.IsFalse(IsValid("a{x}", version));
            Assert.IsFalse(IsValid("[]", version));
            Assert.IsFalse(IsValid("[a-\\d]", version));
            Assert.IsFalse(IsValid("[z-a]", version));
            Assert.IsFalse(IsValid("\\p{Foo}", version));
            Assert.IsFalse(IsValid("\\p{Is}", version));
            Assert.IsFalse(IsValid("a\\", version));
        }
    }

    [TestMethod]

    public void TestGrammarVersionDifferences()
    {
        // A chained range is invalid in XSD 1.0 only
        Assert.IsFalse(IsValid("[a-c-1-4]", XsdVersion.V10));
        Assert.IsTrue(IsValid("[a-c-1-4]", XsdVersion.V11));
        // An unknown block is invalid in XSD 1.0 and matches everything in 1.1
        Assert.IsFalse(IsValid("\\p{IsNoSuchBlock}", XsdVersion.V10));
        Assert.IsTrue(IsValid("\\p{IsNoSuchBlock}", XsdVersion.V11));
        Assert.IsTrue(IsValid("\\p{IsBasicLatin}", XsdVersion.V10));
        Assert.IsTrue(XsdPattern.Compile("\\p{IsNoSuchBlock}+", XsdVersion.V11).Matches("x\u4e2d"));
    }

    [TestMethod]

    public void TestMatching()
    {
        Assert.IsTrue(MatchesImpl("ab", "ab"));
        Assert.IsFalse(MatchesImpl("ab", "xaby"));
        Assert.IsFalse(MatchesImpl("a|b", "ab"));
        Assert.IsTrue(MatchesImpl("a|ab", "ab"));
        // The anchors are ordinary characters
        Assert.IsTrue(MatchesImpl("^a$", "^a$"));
        Assert.IsFalse(MatchesImpl("^a$", "a"));
        Assert.IsTrue(MatchesImpl("[^a]", "^"));
        // '.' excludes the line breaks
        Assert.IsTrue(MatchesImpl(".", "x"));
        Assert.IsFalse(MatchesImpl(".", "\n"));
        Assert.IsFalse(MatchesImpl(".", "\r"));
        Assert.IsTrue(MatchesImpl("[a-z-[aeiou]]+", "bcd"));
        Assert.IsFalse(MatchesImpl("[a-z-[aeiou]]+", "bad"));
        Assert.IsTrue(MatchesImpl("\\i\\c*", "_x1"));
        Assert.IsFalse(MatchesImpl("\\i\\c*", "1x"));
        Assert.IsTrue(MatchesImpl("\\d{3}-\\d{2}", "123-45"));
        Assert.AreEqual("a(b)", XsdPattern.Compile("a(b)", XsdVersion.V10).Source);
    }

    [TestMethod]

    public void TestLongValue()
    {
        // A backtracking-heavy shape on a long value must not overflow the stack
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < 200_000; i++)
            sb.Append(i % 2 == 0 ? 'a' : 'b');
        Assert.IsTrue(MatchesImpl("(a|b)*", sb.ToString()));
    }
}
