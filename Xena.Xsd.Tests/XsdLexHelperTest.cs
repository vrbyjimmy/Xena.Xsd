// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

/// <summary>The lexical helpers of the loader.</summary>
[TestClass]
public sealed class XsdLexHelperTest
{
    [TestMethod]
    public void TestPermissiveNCName()
    {
        Assert.IsTrue(XsdLexHelper.PermissiveNCName("a"));
        Assert.IsTrue(XsdLexHelper.PermissiveNCName("_a.b-c1"));
        // Non-ASCII stays permissive, letter numbers start a name
        Assert.IsTrue(XsdLexHelper.PermissiveNCName("été"));
        Assert.IsTrue(XsdLexHelper.PermissiveNCName("Ⅰx"));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName(""));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName("1a"));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName("-a"));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName("a:b"));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName("a b"));
        Assert.IsFalse(XsdLexHelper.PermissiveNCName("'"));
    }

    [TestMethod]

    public void TestQNameLexical()
    {
        Assert.IsTrue(XsdLexHelper.ValidQNameLexical("a"));
        Assert.IsTrue(XsdLexHelper.ValidQNameLexical("p:a"));
        Assert.IsFalse(XsdLexHelper.ValidQNameLexical("xmlns:a"));
        Assert.IsFalse(XsdLexHelper.ValidQNameLexical(":a"));
        Assert.IsFalse(XsdLexHelper.ValidQNameLexical("a:"));
        Assert.IsFalse(XsdLexHelper.ValidQNameLexical("a:b:c"));
    }

    [TestMethod]

    public void TestAnyURI10()
    {
        Assert.IsTrue(XsdLexHelper.ValidAnyURI10("http://example.org/a?b#c"));
        Assert.IsTrue(XsdLexHelper.ValidAnyURI10("rel/path"));
        Assert.IsTrue(XsdLexHelper.ValidAnyURI10("%20"));
        Assert.IsTrue(XsdLexHelper.ValidAnyURI10("é"));
        Assert.IsFalse(XsdLexHelper.ValidAnyURI10("a b"));
        Assert.IsFalse(XsdLexHelper.ValidAnyURI10("%2"));
        Assert.IsFalse(XsdLexHelper.ValidAnyURI10(":a"));
        Assert.IsFalse(XsdLexHelper.ValidAnyURI10("b:"));
        Assert.IsFalse(XsdLexHelper.ValidAnyURI10("1a:b"));
    }

    [TestMethod]

    public void TestNumbers()
    {
        Assert.AreEqual(5, XsdLexHelper.NonNegInt(" 5 "));
        Assert.AreEqual(5, XsdLexHelper.NonNegInt("+5"));
        Assert.AreEqual(-1, XsdLexHelper.NonNegInt("-1"));
        Assert.AreEqual(-1, XsdLexHelper.NonNegInt("x"));
        Assert.AreEqual(-1, XsdLexHelper.NonNegInt(""));
        Assert.AreEqual(7, XsdLexHelper.AtoiOr("7"));
        Assert.AreEqual(0, XsdLexHelper.AtoiOr("x"));
        Assert.AreEqual(int.MaxValue, XsdLexHelper.AtoiOr("99999999999999999999"));
    }

    [TestMethod]

    public void TestXmlFields()
    {
        Assert.AreEqual("[a, b, c]", JavaExtensions.JavaString(XsdLexHelper.XmlFields("  a\tb\n\r c ")));
        Assert.AreEqual("[]", JavaExtensions.JavaString(XsdLexHelper.XmlFields(" \t ")));
        Assert.IsTrue(XsdLexHelper.LexEqualCollapsed(" a  b ", "a b"));
    }
}
