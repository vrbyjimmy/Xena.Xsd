// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests of what is said about two attribute or element wildcards
/// (Wildcard Subset, Structures 1.1 section 3.10.6.2, Attribute Wildcard
/// Intersection, section 3.10.6.4, the union of section 3.10.6.3 and the
/// overlap of Unique Particle Attribution), checked against the names the
/// wildcards admit. The wildcards are all namespace constraints over the absent
/// namespace, &lt;code&gt;t&lt;/code&gt; and &lt;code&gt;u&lt;/code&gt;; the names are one local
/// name in each of these namespaces and in one other. Ported from go-xslt (Tim
/// Riep, Apache License 2.0) &lt;code&gt;internal/xsd/wildcard_algebra_test.go&lt;/code&gt;
/// (&lt;code&gt;TestWildcardAlgebraMatchesNames&lt;/code&gt;) of v0.5.3, commit 23a4616.
/// </summary>
[TestClass]
public sealed class XsdWildcardAlgebraPropertyTest
{
    private static readonly string[] Namespaces = { "", "t", "u" };
    private static readonly XsdName[] Names = { new XsdName("", "x"),
        new XsdName("t", "x"),
        new XsdName("u", "x"),
        new XsdName("elsewhere", "x") };
    private static readonly List<XsdWildcard> Wildcards = CreateWildcards();


    private static List<XsdWildcard> CreateWildcards()
    {
        List<XsdWildcard> ret = new();
        for (int mask = 0; mask < 1 << Namespaces.Length; mask++)
        {
            XsdWildcard list = new XsdWildcard();
            list.nsMode = XsdWildcard.NsList;
            list.process = XsdWildcard.ProcessStrict;
            XsdWildcard not = new XsdWildcard();
            not.nsMode = XsdWildcard.NsAny;
            not.process = XsdWildcard.ProcessStrict;
            for (int i = 0; i < Namespaces.Length; i++)
                if ((mask & (1 << i)) != 0)
                {
                    list.namespaces.Add(Namespaces[i]);
                    not.notNS.Add(Namespaces[i]);
                }
            ret.Add(list);
            ret.Add(not);
        }
        foreach (var targetNS in Namespaces)
        {
            XsdWildcard other = new XsdWildcard();
            other.nsMode = XsdWildcard.NsOther;
            other.targetNS = targetNS;
            other.process = XsdWildcard.ProcessStrict;
            ret.Add(other);
        }
        return ret;
    }

    private static Generator<XsdWildcard> WildcardsImpl()
    {
        return Generators.Ints(0, Wildcards.Count - 1).Map(index => Wildcards[index]);
    }

    private static string Show(XsdWildcard wc)
    {
        return wc.nsMode + wc.namespaces + " not " + wc.notNS + " tns '" + wc.targetNS + "'";
    }

    private static bool IsSubsetByNames(XsdWildcard a, XsdWildcard b)
    {
        foreach (var name in Names)
            if (a.Matches(name) && !b.Matches(name))
                return false;
        return true;
    }

    /// <summary>
    /// Model property: the intersection admits exactly the names both wildcards
    /// admit, the wildcards overlap exactly if a name is admitted by both, and the
    /// subset check of 1.1 agrees with the names; under 1.0 two negations
    /// (&lt;code&gt;##other&lt;/code&gt;) are only subsets of each other with the same
    /// target namespace (Wildcard Subset clause 2 of 1.0).
    /// </summary>
    [TestMethod]
    public void TestIntersectionSubsetAndOverlapMatchNames()
    {
        new PropertyChecker().SetTries(1000).ForAll(WildcardsImpl(), WildcardsImpl(), (a, b) => {
            string what = Show(a) + " and " + Show(b);
            XsdWildcard? both = XsdComponentParser.IntersectWildcards(a, b, true);
            bool overlap = false;
            foreach (var name in Names)
            {
                bool inBoth = a.Matches(name) && b.Matches(name);
                overlap |= inBoth;
                Assert.AreEqual((inBoth), (both!.Matches(name)), what + ": intersection admits " + name);
            }
            bool subset = IsSubsetByNames(a, b);
            Assert.AreEqual((subset), (XsdRestrictionChecker.NsSubset(a, b, XsdVersion.V11)), what + ": 1.1 subset");
            if (XsdWildcard.NsOther.Equals(a.nsMode) && XsdWildcard.NsOther.Equals(b.nsMode))
                subset = a.targetNS.Equals(b.targetNS);
            Assert.AreEqual((subset), (XsdRestrictionChecker.NsSubset(a, b, XsdVersion.V10)), what + ": 1.0 subset");
            Assert.AreEqual((overlap), (XsdUpa.WildcardsOverlap(a, b)), what + ": overlap");
        });
    }

    /// <summary>
    /// Model property: the union of two wildcards (the parts of an attribute
    /// wildcard gathered by extension, 1.1 section 3.10.6.3) is a subset of a
    /// third wildcard, and the third a subset of the union, exactly as the names
    /// say.
    /// </summary>
    [TestMethod]
    public void TestUnionSubsetMatchesNames()
    {
        new PropertyChecker().SetTries(2000).ForAll(WildcardsImpl(), WildcardsImpl(), WildcardsImpl(), (a, b, c) => {
            XsdWildcard union = new XsdWildcard();
            union.parts.Add(a);
            union.parts.Add(b);
            string what = Show(a) + " or " + Show(b) + " compared with " + Show(c);
            Assert.AreEqual((IsSubsetByNames(union, c)), (XsdRestrictionChecker.NsSubset(union, c, XsdVersion.V11)), what + ": union within");
            Assert.AreEqual((IsSubsetByNames(c, union)), (XsdRestrictionChecker.NsSubset(c, union, XsdVersion.V11)), what + ": union around");
        });
    }
}
