// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Ops;
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// The whiteSpace facet: modes, ranks and normalisation (from go-xslt
/// <code>simpletype.go</code>).
/// </summary>
sealed class XsdWhiteSpace
{
    internal const string Preserve = "preserve";
    internal const string Replace = "replace";
    internal const string Collapse = "collapse";

    private static readonly XsdWhiteSpace Instance = new XsdWhiteSpace();

    private XsdWhiteSpace()
    {}


    internal static string PrimitiveWhiteSpace(AtomicType prim, XsdVariety variety)
    {
        if (variety == XsdVariety.List)
            return Collapse;
        if (variety == XsdVariety.Union)
            return Preserve;
        switch (prim)
        {
            case AtomicType.String:
            case AtomicType.UntypedAtomic:
            case AtomicType.AnyAtomicType:
                return Preserve;
            case AtomicType.NormalizedString:
                return Replace;
            default:
                return Collapse;
        }
    }

    internal static int Rank(string mode)
    {
        switch (mode)
        {
            case Replace:
                return 1;
            case Collapse:
                return 2;
            default:
                return 0;
        }
    }


    internal static string Stronger(string a, string b)
    {
        return Rank(b) > Rank(a) ? b : a;
    }


    internal static string Apply(string mode, string s)
    {
        switch (mode)
        {
            case Replace:
                return XsdLexical.ReplaceWhitespace(s);
            case Collapse:
                return XsdLexical.CollapseWhitespace(s);
            default:
                return s;
        }
    }


    internal static string CollapseText(string s)
    {
        return XsdLexical.CollapseWhitespace(s);
    }
}
