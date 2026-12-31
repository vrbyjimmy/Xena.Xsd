// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Direct tests of XsdRestrictionChecker: the wildcard namespace subset
/// and the bounds of the recursion. The schema level behaviour is covered by
/// XsdRestrictionDerivationTest and XsdWildcardRestrictionTest.
/// </summary>
[TestClass]
public sealed class XsdRestrictionCheckerTest
{
    private static XsdWildcard Any()
    {
        XsdWildcard ret = new XsdWildcard();
        ret.nsMode = XsdWildcard.NsAny;
        ret.process = XsdWildcard.ProcessLax;
        return ret;
    }

    private static XsdWildcard Other(string target)
    {
        XsdWildcard ret = new XsdWildcard();
        ret.nsMode = XsdWildcard.NsOther;
        ret.targetNS = target;
        ret.process = XsdWildcard.ProcessLax;
        return ret;
    }

    private static XsdWildcard List(params string[] namespaces)
    {
        XsdWildcard ret = new XsdWildcard();
        ret.nsMode = XsdWildcard.NsList;
        ret.namespaces.AddRange(namespaces);
        ret.process = XsdWildcard.ProcessLax;
        return ret;
    }

    private static XsdWildcard Not(XsdWildcard @base, params string[] notNamespaces)
    {
        @base.notNS.AddRange(notNamespaces);
        return @base;
    }

    [TestMethod]

    public void TestNsSubsetPositive()
    {
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Any(), Any(), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Other("urn:t"), Any(), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(List("urn:a"), Any(), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Other("urn:t"), Other("urn:t"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(List("urn:a", "urn:b"), Other("urn:t"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(List("urn:a"), List("urn:a", "urn:b"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(List(), List("urn:a"), XsdVersion.V11));
    }

    [TestMethod]

    public void TestNsSubsetNegative()
    {
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Any(), Other("urn:t"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Other("urn:u"), Other("urn:t"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(List("urn:t"), Other("urn:t"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(List(""), Other("urn:t"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Any(), List("urn:a"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Other("urn:t"), List("urn:a"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(List("urn:a", "urn:c"), List("urn:a", "urn:b"), XsdVersion.V11));
    }

    [TestMethod]

    public void TestNsSubsetNegated()
    {
        // b = any but urn:x
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(List("urn:y"), Not(Any(), "urn:x"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(List("urn:x"), Not(Any(), "urn:x"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:x", "urn:y"), Not(Any(), "urn:x"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:y"), Not(Any(), "urn:x"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Other("urn:t"), Not(Any(), "urn:x"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Other("urn:t"), Not(Any(), "urn:t", ""), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Any(), Not(Any(), "urn:x"), XsdVersion.V11));
        // a = any but urn:x
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:x"), Any(), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:x"), List("urn:y"), XsdVersion.V11));
        Assert.IsTrue(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:t", ""), Other("urn:t"), XsdVersion.V11));
        Assert.IsFalse(XsdRestrictionChecker.NsSubset(Not(Any(), "urn:t"), Other("urn:t"), XsdVersion.V11));
    }

    [TestMethod]

    public void TestFlags()
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>", null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict);
        XsdRestrictionChecker checker = new XsdRestrictionChecker(compiled.Schema!);
        Assert.IsFalse(checker.IsInMapAndSum);
        Assert.IsTrue(new XsdRestrictionChecker(compiled.Schema!, true).IsInMapAndSum);
        Assert.IsTrue(checker.Schema == compiled.Schema);
        // Both empty
        Assert.IsTrue(checker.ParticleRestrictsOK(null, null));
        XsdParticle required = new XsdParticle(1, 1, new XsdElementDecl(new XsdName("", "a")));
        Assert.IsFalse(checker.ParticleRestrictsOK(null, required));
        Assert.IsTrue(checker.ParticleRestrictsOK(null, new XsdParticle(0, 1, required.term)));
        Assert.IsFalse(checker.ParticleRestrictsOK(required, null));
        Assert.IsTrue(XsdRestrictionChecker.MatchesOnlyEmpty(new XsdParticle(1, 1, new XsdModelGroup())));
        Assert.IsFalse(XsdRestrictionChecker.MatchesOnlyEmpty(required));
    }

    /// <summary>Very deep content models give no verdict instead of overflowing the stack.</summary>
    [TestMethod]
    public void TestDeeplyNestedModelsAreBounded()
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>", null, XsdVersion.V11);
        XsdElementDecl decl = new XsdElementDecl(new XsdName("", "a"));
        XsdParticle deep = new XsdParticle(1, 1, decl);
        XsdParticle deepChoice = new XsdParticle(1, 2, decl);
        for (int i = 0; i < 20000; i++)
        {
            XsdModelGroup seq = new XsdModelGroup(XsdCompositor.Sequence);
            seq.particles.Add(deep);
            seq.particles.Add(new XsdParticle(0, 1, decl));
            deep = new XsdParticle(1, 1, seq);
            XsdModelGroup choice = new XsdModelGroup(XsdCompositor.Choice);
            choice.particles.Add(deepChoice);
            deepChoice = new XsdParticle(1, 2, choice);
        }
        XsdRestrictionChecker checker = new XsdRestrictionChecker(compiled.Schema!);
        try
        {
            checker.ParticleRestrictsOK(deep, deepChoice);
            Assert.Fail();
        }
        catch (XsdUnsupportedException)
        {
            // expected
        }
        try
        {
            XsdRestrictionChecker.MatchesOnlyEmpty(deep);
            Assert.Fail();
        }
        catch (XsdUnsupportedException)
        {
            // expected
        }
        // The checker stays usable after the bound was hit
        Assert.IsTrue(checker.ParticleRestrictsOK(null, null));
    }
}
