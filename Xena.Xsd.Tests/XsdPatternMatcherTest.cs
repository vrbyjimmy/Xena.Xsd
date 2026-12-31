// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>Test class for class XsdPatternMatcher.</summary>
[TestClass]
public sealed class XsdPatternMatcherTest
{
    [TestMethod]
    public void TestBasic()
    {
        XsdPatternMatcher matcher = XsdPatternMatcher.Compile("[A-Z]{2}[0-9]+", XsdVersion.V10);
        Assert.IsTrue(matcher.Matches("DE123"));
        // Anchored at both ends
        Assert.IsFalse(matcher.Matches("xDE123"));
        Assert.IsFalse(matcher.Matches("DE123x"));
        Assert.IsFalse(matcher.Matches("D1"));

        // XSD specifics: no anchors (^ and $ are literals), class subtraction, name characters
        Assert.IsTrue(XsdPatternMatcher.Compile("^a$", XsdVersion.V10).Matches("^a$"));
        Assert.IsTrue(XsdPatternMatcher.Compile("[a-z-[aeiou]]+", XsdVersion.V10).Matches("bcd"));
        Assert.IsFalse(XsdPatternMatcher.Compile("[a-z-[aeiou]]+", XsdVersion.V10).Matches("bad"));
        Assert.IsTrue(XsdPatternMatcher.Compile("\\i\\c*", XsdVersion.V10).Matches("_a1"));
    }

    public void TestInvalidGrammar()
    {
        // Lazy quantifiers are not XSD
        XsdPatternMatcher.Compile("a+?", XsdVersion.V10);
    }
}
