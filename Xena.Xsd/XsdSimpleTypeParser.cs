// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Compiles <code>xs:simpleType</code> definitions (go-xslt
/// <code>loader.go</code>: <code>parseSimpleTypeInto</code>,
/// <code>parseRestriction</code>, <code>parseList</code>,
/// <code>parseUnion</code>, <code>parseFacets</code>,
/// <code>checkFacetConsistency</code>, <code>checkNotationUsable</code>;
/// <code>structure.go</code>: <code>checkSimpleTypeStructure</code>). The
/// facet-value checks and the pattern compilation are phase V3
/// (XsdFacetValidator, XsdPattern).
/// </summary>
sealed class XsdSimpleTypeParser
{
    private const int MaxChain = 64;

    private readonly XsdCompiler c;
    /// <summary>
    /// Every simple type whose definition is being parsed, with its derivation
    /// kind (restriction, list or union). A reference to one from inside its own
    /// definition is a circular derivation, tolerated only as a union member in
    /// XSD 1.0 (see ._closeUnion).
    /// </summary>
    private readonly Dictionary<XsdSimpleType, string> open = new(ReferenceEqualityComparer.Instance);

    internal XsdSimpleTypeParser(XsdCompiler compiler)
    {
        this.c = compiler;
    }

    /// <summary>
    /// go-xslt <code>checkSimpleTypeStructure</code>: at most one leading
    /// annotation, exactly one of restriction/list/union, a name exactly on
    /// top-level definitions, and a base by reference or inline, never both.
    /// </summary>
    private static void CheckSimpleTypeStructure(IXdmNode node)
    {
        int annot = 0;
        int deriv = 0;
        bool sawDeriv = false;
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            switch (XsdNodes.LocalName(child))
            {
                case "annotation":
                    annot++;
                    if (sawDeriv)
                        throw XsdCompiler.Invalid("", "xs:annotation must be the first child of xs:simpleType");
                    break;
                case "restriction":
                case "list":
                case "union":
                    deriv++;
                    sawDeriv = true;
                    break;
                default:
                    sawDeriv = true;
                    break;
            }
        }
        if (annot > 1)
            throw XsdCompiler.Invalid("", "xs:simpleType has more than one annotation");
        if (deriv != 1)
            throw XsdCompiler.Invalid("", "xs:simpleType must have exactly one of restriction/list/union");
        bool named = XsdNodes.HasAttr(node, "name");
        bool topLevel = XsdNodes.IsTopLevelParent(node.Parent);
        if (named && !topLevel)
            throw XsdCompiler.Invalid("st-props-correct", "a local xs:simpleType must not have a name");
        if (!named && topLevel)
            throw XsdCompiler.Invalid("st-props-correct", "a top-level xs:simpleType requires a name");
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string refAttr;
            switch (XsdNodes.LocalName(child))
            {
                case "restriction":
                    refAttr = "base";
                    break;
                case "list":
                    refAttr = "itemType";
                    break;
                default:
                    continue;
            }
            int inline = 0;
            foreach (var sub in XsdNodes.Children(child))
                if (XsdNodes.IsXS(sub, "simpleType"))
                    inline++;
            bool hasRef = XsdNodes.HasAttr(child, refAttr);
            if (inline > 1)
                throw XsdCompiler.Invalid("", "xs:" + XsdNodes.LocalName(child) + " may hold at most one inline xs:simpleType");
            if (hasRef && inline > 0)
                throw XsdCompiler.Invalid("", "xs:" +
                    XsdNodes.LocalName(child) +
                    " has both @" +
                    refAttr +
                    " and an inline xs:simpleType");
        }
    }

    /// <summary>
    /// go-xslt <code>scalarFacet</code>: a facet's declared value by element name,
    /// for the fixed-facet comparison.
    /// </summary>
    private static string? ScalarFacet(XsdFacetSet fs, string name)
    {
        switch (name)
        {
            case "whiteSpace":
                return fs.whiteSpace.Length == 0 ? null : fs.whiteSpace;
            case "explicitTimezone":
                return fs.explicitTZ.Length == 0 ? null : fs.explicitTZ;
            case "length":
                return fs.hasLength ? fs.length.ToString(CultureInfo.InvariantCulture) : null;
            case "minLength":
                return fs.hasMinLength ? fs.minLength.ToString(CultureInfo.InvariantCulture) : null;
            case "maxLength":
                return fs.hasMaxLength ? fs.maxLength.ToString(CultureInfo.InvariantCulture) : null;
            case "totalDigits":
                return fs.hasTotalDigits ? fs.totalDigits.ToString(CultureInfo.InvariantCulture) : null;
            case "fractionDigits":
                return fs.hasFractionDigits ? fs.fractionDigits.ToString(CultureInfo.InvariantCulture) : null;
            case "minInclusive":
                return fs.hasMinIncl ? fs.minIncl : null;
            case "maxInclusive":
                return fs.hasMaxIncl ? fs.maxIncl : null;
            case "minExclusive":
                return fs.hasMinExcl ? fs.minExcl : null;
            case "maxExclusive":
                return fs.hasMaxExcl ? fs.maxExcl : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// go-xslt <code>builtinIntBounds</code>: the implicit inclusive bounds of a
    /// bounded built-in integer type (<code>null</code> for an unbounded side).
    /// </summary>
    private static string[] BuiltinIntBounds(AtomicType type)
    {
        switch (type)
        {
            case AtomicType.PositiveInteger:
                return new string[] { "1", null! };
            case AtomicType.NonNegativeInteger:
                return new string[] { "0", null! };
            case AtomicType.NegativeInteger:
                return new string[] { null!, "-1" };
            case AtomicType.NonPositiveInteger:
                return new string[] { null!, "0" };
            case AtomicType.Long:
                return new string[] { "-9223372036854775808", "9223372036854775807" };
            case AtomicType.Int:
                return new string[] { "-2147483648", "2147483647" };
            case AtomicType.Short:
                return new string[] { "-32768", "32767" };
            case AtomicType.Byte:
                return new string[] { "-128", "127" };
            case AtomicType.UnsignedLong:
                return new string[] { "0", "18446744073709551615" };
            case AtomicType.UnsignedInt:
                return new string[] { "0", "4294967295" };
            case AtomicType.UnsignedShort:
                return new string[] { "0", "65535" };
            case AtomicType.UnsignedByte:
                return new string[] { "0", "255" };
            default:
                return new string[] { null!, null! };
        }
    }

    /// <summary>
    /// go-xslt <code>holdsList</code>: whether a type is a list or a union with a
    /// list among its members, at any depth (Datatypes 2.5.1.2: no item type for
    /// a list). Iterative; a member seen before is not looked at again.
    /// </summary>
    private static bool HoldsList(XsdSimpleType type)
    {
        HashSet<XsdSimpleType> seen = new(ReferenceEqualityComparer.Instance);
        List<XsdSimpleType> todo = [type];
        while (todo.Count != 0)
        {
            XsdSimpleType cur = todo.RemoveLast();
            if (!seen.Add(cur))
                continue;
            if (cur.variety == XsdVariety.List)
                return true;
            if (cur.variety == XsdVariety.Union && cur.members != null)
                todo.AddRange(cur.members);
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>checkLengthFacets</code>: "length and minLength or
    /// maxLength" (Datatypes 4.3.1.4, the same in 1.0 and 1.1) - beside a length,
    /// a minLength may not be greater nor a maxLength less, whichever of them is
    /// inherited; a length may not differ from the length of a base (length
    /// valid restriction); and minLength may not exceed maxLength (4.3.2.4). The
    /// other half of the rule, that a minLength or maxLength beside a length has
    /// to come from a type without the length, is enforced within one
    /// restriction only: the conformance suite holds a maxLength added to an
    /// inherited length of the same value valid (errF001, W3C bug 4681).
    /// </summary>
    private static void CheckLengthFacets(XsdSimpleType type)
    {
        XsdFacetSet f = type.facets;
        if (!f.hasLength && !f.hasMinLength && !f.hasMaxLength)
            return;
        // The nearest length, minLength and maxLength, own or inherited
        int length = -1;
        int min = -1;
        int max = -1;
        XsdSimpleType? b = type;
        for (int n = 0; b != null && n < MaxChain; n++)
        {
            XsdFacetSet bf = b.facets;
            if (bf.hasLength && length < 0)
                length = bf.length;
            if (bf.hasMinLength && min < 0)
                min = bf.minLength;
            if (bf.hasMaxLength && max < 0)
                max = bf.maxLength;
            if (b.baseBuiltin)
                break;
            b = b.@base;
        }
        if (f.hasLength)
        {
            b = type.@base!;
            for (int n = 0; b != null && n < MaxChain; n++)
            {
                if (b.facets.hasLength && b.facets.length != length)
                    throw XsdCompiler.Invalid("length-valid-restriction", "length " + length + " is not the length " + b.facets.length + " of the base type");
                b = b.@base!;
            }
        }
        if (min >= 0 && max >= 0 && min > max)
            throw XsdCompiler.Invalid("minLength-less-than-equal-to-maxLength", "minLength " + min + " is greater than maxLength " + max);
        if (length < 0)
            return;
        if (min > length)
            throw XsdCompiler.Invalid("length-minLength-maxLength", "minLength " + min + " is greater than length " + length);
        if (max >= 0 && max < length)
            throw XsdCompiler.Invalid("length-minLength-maxLength", "maxLength " + max + " is less than length " + length);
    }

    /// <summary>
    /// go-xslt <code>checkFacetLiterals</code>: the values written in the
    /// enumeration and bounding facets of a restriction are read as values of
    /// the base type (Datatypes 4.3.5.2, 4.3.7.2), so each has to be a valid
    /// value of the base with all its facets. A bound outside a bound of the
    /// base is left to the bound comparison of ._checkFacetConsistency.
    /// </summary>
    private static void CheckFacetLiterals(XsdSimpleType type, IXdmNode restriction, XsdVersion version)
    {
        if (type.@base == null)
            return;
        foreach (var facet in XsdNodes.Children(restriction))
        {
            if (!XsdNodes.IsXSElement(facet))
                continue;
            string facetText = XsdNodes.LocalName(facet);
            bool @enum;
            switch (facetText)
            {
                case "enumeration":
                    @enum = true;
                    break;
                case "minInclusive":
                case "maxInclusive":
                case "minExclusive":
                case "maxExclusive":
                    @enum = false;
                    break;
                default:
                    continue;
            }
            string? attr = XsdNodes.Attr(facet, "value");
            string value = attr == null ? "" : attr;
            try
            {
                XsdSimpleTypeValidator.ValidateIn(type.@base, value, facet, version);
            }
            catch (XsdInvalidException ex)
            {
                string code = ex.Error.Code;
                bool boundError = "cvc-minInclusive-valid".Equals(code) ||
                    "cvc-maxInclusive-valid".Equals(code) ||
                    "cvc-minExclusive-valid".Equals(code) ||
                    "cvc-maxExclusive-valid".Equals(code);
                if (@enum || !boundError)
                    throw XsdCompiler.Invalid(facetText + "-valid-restriction", facetText +
                        " value " +
                        XsdLexHelper.Quote(value) +
                        " is not a value of the base type: " +
                        ex.Error.Message);
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkFacetConsistency</code>: a restriction step's facets
    /// narrow, never loosen, the corresponding facets of its base.
    /// </summary>
    private static void CheckFacetConsistency(XsdSimpleType type, XsdVersion version)
    {
        if (type.@base == null && !type.baseBuiltin)
            return;
        XsdFacetSet f = type.facets;
        int baseMaxLen = -1;
        int baseMinLen = -1;
        int baseTotal = -1;
        int baseFrac = -1;
        XsdSimpleType? b = type.@base;
        for (int n = 0; b != null && n < MaxChain; n++)
        {
            XsdFacetSet bf = b.facets;
            if (bf.hasMaxLength && (baseMaxLen < 0 || bf.maxLength < baseMaxLen))
                baseMaxLen = bf.maxLength;
            if (bf.hasMinLength && bf.minLength > baseMinLen)
                baseMinLen = bf.minLength;
            if (bf.hasTotalDigits && (baseTotal < 0 || bf.totalDigits < baseTotal))
                baseTotal = bf.totalDigits;
            if (bf.hasFractionDigits && (baseFrac < 0 || bf.fractionDigits < baseFrac))
                baseFrac = bf.fractionDigits;
            if (b.baseBuiltin)
                break;
            b = b.@base;
        }
        if (f.hasMaxLength && baseMaxLen >= 0 && f.maxLength > baseMaxLen)
            throw XsdCompiler.Invalid("", "maxLength exceeds the base maxLength");
        if (f.hasMinLength && baseMinLen >= 0 && f.minLength < baseMinLen)
            throw XsdCompiler.Invalid("", "minLength is below the base minLength");
        // A derived maxLength below an inherited minLength empties the type
        if (f.hasMaxLength && baseMinLen >= 0 && f.maxLength < baseMinLen)
            throw XsdCompiler.Invalid("", "maxLength is below the base minLength");
        // length may co-occur with minLength/maxLength only when that facet is
        // inherited (WG bug 6446)
        if (f.hasLength && f.hasMinLength && baseMinLen < 0)
            throw XsdCompiler.Invalid("length-minLength-maxLength", "length cannot appear with minLength unless minLength is inherited");
        if (f.hasLength && f.hasMaxLength && baseMaxLen < 0)
            throw XsdCompiler.Invalid("length-minLength-maxLength", "length cannot appear with maxLength unless maxLength is inherited");
        // Enumeration literals of a list or union restriction must be valid against
        // the base (Datatypes 1.1 and 1.0 4.3.5.5: each value is in the value
        // space of the base); the atomic case is checked in validateFacetValues
        CheckLengthFacets(type);
        if (f.hasTotalDigits && baseTotal >= 0 && f.totalDigits > baseTotal)
            throw XsdCompiler.Invalid("", "totalDigits exceeds the base totalDigits");
        if (f.hasFractionDigits && baseFrac >= 0 && f.fractionDigits > baseFrac)
            throw XsdCompiler.Invalid("", "fractionDigits exceeds the base fractionDigits");
        if (f.whiteSpace.Length != 0)
        {
            // The base's effective whiteSpace: from the base chain, or the builtin's
            // own default for a direct builtin restriction
            string baseWS = XsdWhiteSpace.PrimitiveWhiteSpace(type.ResolvePrim(), type.variety);
            if (type.@base != null)
                baseWS = type.@base.EffectiveWhiteSpace();
            if (XsdWhiteSpace.Rank(f.whiteSpace) < XsdWhiteSpace.Rank(baseWS))
                throw XsdCompiler.Invalid("", "whiteSpace " +
                    XsdLexHelper.Quote(f.whiteSpace) +
                    " weakens the base whiteSpace " +
                    XsdLexHelper.Quote(baseWS));
        }
        // Bounds narrowing across facet kinds; the nearest base bound of either
        // kind is the effective one
        string bHi = "";
        string bLo = "";
        bool bHiExcl = false;
        bool bLoExcl = false;
        b = type.@base!;
        for (int n = 0; b != null && n < MaxChain; n++)
        {
            XsdFacetSet bf = b.facets;
            if (bHi.Length == 0)
            {
                if (bf.hasMaxIncl)
                {
                    bHi = bf.maxIncl;
                    bHiExcl = false;
                }
                else
                    if (bf.hasMaxExcl)
                    {
                        bHi = bf.maxExcl;
                        bHiExcl = true;
                    }
            }
            if (bLo.Length == 0)
            {
                if (bf.hasMinIncl)
                {
                    bLo = bf.minIncl;
                    bLoExcl = false;
                }
                else
                    if (bf.hasMinExcl)
                    {
                        bLo = bf.minExcl;
                        bLoExcl = true;
                    }
            }
            if (b.baseBuiltin)
                break;
            b = b.@base;
        }
        AtomicType prim = type.ResolvePrim();
        string dHi = f.maxIncl;
        bool dHiExcl = false;
        bool dHasHi = f.hasMaxIncl;
        if (f.hasMaxExcl)
        {
            dHi = f.maxExcl;
            dHiExcl = true;
            dHasHi = true;
        }
        string dLo = f.minIncl;
        bool dLoExcl = false;
        bool dHasLo = f.hasMinIncl;
        if (f.hasMinExcl)
        {
            dLo = f.minExcl;
            dLoExcl = true;
            dHasLo = true;
        }
        if (dHasHi && bHi.Length != 0)
        {
            int? cmp = XsdValueCompare.CompareLexical(dHi, bHi, prim);
            if (cmp != null)
            {
                int c = cmp.Value;
                if (c > 0 || (c == 0 && bHiExcl && !dHiExcl))
                    throw XsdCompiler.Invalid("", "upper bound " +
                        XsdLexHelper.Quote(dHi) +
                        " loosens the base upper bound " +
                        XsdLexHelper.Quote(bHi));
            }
        }
        if (dHasLo && bLo.Length != 0)
        {
            int? cmp = XsdValueCompare.CompareLexical(dLo, bLo, prim);
            if (cmp != null)
            {
                int c = cmp.Value;
                if (c < 0 || (c == 0 && bLoExcl && !dLoExcl))
                    throw XsdCompiler.Invalid("", "lower bound " +
                        XsdLexHelper.Quote(dLo) +
                        " loosens the base lower bound " +
                        XsdLexHelper.Quote(bLo));
            }
        }
        // Cross-direction: a derived upper bound below the base's lower bound (or
        // vice versa) yields an empty value space
        if (dHasHi && bLo.Length != 0)
        {
            int? cmp = XsdValueCompare.CompareLexical(dHi, bLo, prim);
            if (cmp != null)
            {
                int c = cmp.Value;
                if (c < 0 || (c == 0 && (dHiExcl || bLoExcl)))
                    throw XsdCompiler.Invalid("", "upper bound " +
                        XsdLexHelper.Quote(dHi) +
                        " is below the base lower bound " +
                        XsdLexHelper.Quote(bLo));
            }
        }
        if (dHasLo && bHi.Length != 0)
        {
            int? cmp = XsdValueCompare.CompareLexical(dLo, bHi, prim);
            if (cmp != null)
            {
                int c = cmp.Value;
                // An exclusive bound equal to an inclusive base bound is an error since
                // 1.1 only: Datatypes 1.0 4.3.9.4 has "greater", 1.1 "greater than or
                // equal to"
                if (c > 0 || (c == 0 && ((dLoExcl && version != XsdVersion.V10) || bHiExcl)))
                    throw XsdCompiler.Invalid("", "lower bound " +
                        XsdLexHelper.Quote(dLo) +
                        " is above the base upper bound " +
                        XsdLexHelper.Quote(bHi));
            }
        }
        // Built-in implicit bounds of the bounded integer types, compared as
        // xs:integer
        if (prim.IsIntegerFamily)
        {
            string[] bounds = BuiltinIntBounds(prim);
            if (dHasHi && bounds[0] != null)
            {
                int? cmp = XsdValueCompare.CompareLexical(dHi, bounds[0], AtomicType.Integer);
                if (cmp != null && (cmp.Value < 0 || (cmp.Value == 0 && dHiExcl)))
                    throw XsdCompiler.Invalid("", "upper bound " +
                        XsdLexHelper.Quote(dHi) +
                        " empties the " +
                        prim.QualifiedName +
                        " value space");
            }
            if (dHasLo && bounds[1] != null)
            {
                int? cmp = XsdValueCompare.CompareLexical(dLo, bounds[1], AtomicType.Integer);
                if (cmp != null && (cmp.Value > 0 || (cmp.Value == 0 && dLoExcl && version != XsdVersion.V10)))
                    throw XsdCompiler.Invalid("", "lower bound " +
                        XsdLexHelper.Quote(dLo) +
                        " empties the " +
                        prim.QualifiedName +
                        " value space");
            }
        }
        // explicitTimezone Valid Restriction: a base required/prohibited pins the
        // value; the nearest base declaration wins
        if (f.explicitTZ.Length != 0)
        {
            b = type.@base!;
            for (int n = 0; b != null && n < MaxChain; n++)
            {
                string bz = b.facets.explicitTZ;
                if (bz.Length != 0)
                {
                    if (("required".Equals(bz) || "prohibited".Equals(bz)) && !f.explicitTZ.Equals(bz))
                        throw XsdCompiler.Invalid("", "explicitTimezone " +
                            XsdLexHelper.Quote(f.explicitTZ) +
                            " cannot loosen the base's " +
                            XsdLexHelper.Quote(bz));
                    break;
                }
                b = b.@base;
            }
        }
        // Fixed-facet preservation: a facet declared fixed anywhere in the base
        // chain may not take a different value
        b = type.@base!;
        for (int n = 0; b != null && n < MaxChain; n++)
        {
            foreach (var name in b.facets.@fixed)
            {
                string? bv = ScalarFacet(b.facets, name);
                string? dv = ScalarFacet(f, name);
                if (bv != null && dv != null && !dv.Equals(bv))
                {
                    // Datatypes 1.1 sections 4.3.7 to 4.3.10: a bound is a value, so a
                    // fixed bound may be written again in another form (3 and 3.0)
                    if (name.EndsWith("clusive", StringComparison.Ordinal))
                    {
                        int? cmp = XsdValueCompare.CompareLexical(dv, bv, prim);
                        if (cmp != null && cmp.Value == 0)
                            continue;
                    }
                    throw XsdCompiler.Invalid("", "facet " + name + " is fixed to " + XsdLexHelper.Quote(bv) + " in the base type");
                }
            }
            b = b.@base;
        }
    }

    /// <summary>
    /// Recursive worker of .checkNotationUsable(XsdSimpleType). A union is
    /// checked member by member, each union only once. An atomic type whose
    /// primitive is xs:NOTATION must have an enumeration facet on itself or on a
    /// type of its base chain (the nearest one counts), and every enumeration
    /// value must name a declared notation, compared by local name only (the
    /// part after the last colon). Lists and other atomic types pass. A
    /// <code>null</code> type and a walk deeper than .MAX_CHAIN pass as
    /// well.
    /// </summary>
    private void CheckNotationUsableImpl(XsdSimpleType? type, int depth, HashSet<XsdSimpleType> visited)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null || depth > MaxChain)
            return;
        // A union reachable along several paths (or from itself) is walked once
        if (type.variety == XsdVariety.Union && !visited.Add(type))
            return;
        // A union used as a declaration's type may not carry a bare xs:NOTATION
        // as a direct member; one nested a union deeper escapes
        if (type.variety == XsdVariety.Union)
        {
            foreach (var member in type.members)
                CheckNotationUsableImpl(member, depth + 1, visited);
            return;
        }
        if (type.variety != XsdVariety.Atomic || type.ResolvePrim() != AtomicType.Notation)
            return;
        XsdSimpleType? s = type;
        for (int n = 0; s != null && n < MaxChain; n++)
        {
            if (s.facets.hasEnum)
            {
                // Each enumeration value must name a declared notation, by expanded
                // name
                List<string> enums = s.facets.enumeration;
                for (int i = 0; i < enums.Count; i++)
                {
                    string qName = i < s.facets.enumQName.Count ? s.facets.enumQName[i] : "";
                    if (!this.c.notations.Contains(qName))
                        throw XsdCompiler.Invalid("enumeration-valid-notation", "enumeration value " +
                            XsdLexHelper.Quote(enums[i]) +
                            " does not name a declared notation");
                }
                return;
            }
            s = s.@base;
        }
        throw XsdCompiler.Invalid("enumeration-required-notation", "xs:NOTATION may only be used through a restriction with an enumeration facet");
    }

    /// <summary>
    /// go-xslt <code>unionReaches</code>: whether aTarget is reachable from the
    /// given members along union membership (a restriction of a union carries its
    /// base's members, so that edge is covered too). Iterative, each type entered
    /// once.
    /// </summary>
    private static bool UnionReaches(IEnumerable<XsdSimpleType> members, XsdSimpleType target, XsdSimpleType start)
    {
        HashSet<XsdSimpleType> seen = new(ReferenceEqualityComparer.Instance);
        seen.Add(start);
        Stack<XsdSimpleType> todo = new();
        foreach (var member in members)
            todo.Push(member);
        while (todo.Count != 0)
        {
            XsdSimpleType member = todo.Pop();
            if (member == target)
                return true;
            if (member == null || !seen.Add(member))
                continue;
            foreach (var sub in member.members)
                todo.Push(sub);
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>closeUnion</code>: end the construction of a union's member
    /// list. XSD 1.0 tolerates a cycle of unions (stE110); left in the component
    /// graph it would send every later walk over members into unbounded
    /// recursion. A union's value space is the union of its members' value
    /// spaces, so the least fixed point of a cycle is the members from which the
    /// union is not reachable, collected in member order through the cyclic ones.
    /// XSD 1.1 forbids the cycle (cos-no-circular-unions). Afterwards no cycle
    /// runs through a finished union.
    /// </summary>
    private void CloseUnion(XsdSimpleType type)
    {
        if (!UnionReaches(type.members, type, type))
            return;
        if (this.c.IsXsd11)
            throw Circular();
        List<XsdSimpleType> members = new();
        HashSet<XsdSimpleType> seen = new(ReferenceEqualityComparer.Instance);
        seen.Add(type);
        // Depth-first in member order without recursion
        Stack<IEnumerator<XsdSimpleType>> stack = new();
        stack.Push(((IEnumerable<XsdSimpleType>)type.members).GetEnumerator());
        while (stack.Count != 0)
        {
            IEnumerator<XsdSimpleType> it = stack.Peek();
            if (!it.MoveNext())
            {
                stack.Pop();
                continue;
            }
            XsdSimpleType member = it.Current;
            if (member == null || !seen.Add(member))
                continue;
            if (UnionReaches(member.members, type, member))
                stack.Push(((IEnumerable<XsdSimpleType>)member.members).GetEnumerator());
            else
                members.Add(member);
        }
        // A new list: a restriction shares its base's list
        type.members = members;
    }


    private static XsdInvalidException Circular()
    {
        return XsdCompiler.Invalid("", "circular simpleType derivation");
    }

    /// <summary>
    /// Fill a simple type from its xs:restriction. The base is the type named by
    /// <code>base</code> (a type still being parsed is a circular derivation,
    /// and its {final} must allow restriction) or the inline xs:simpleType. A
    /// restriction of a non-built-in list or union takes over the variety and
    /// the item type or member list of its base (a union is then closed, see
    /// ._closeUnion); otherwise the type is atomic. Then the facets are
    /// parsed and checked for consistency with the base chain, the xs:NOTATION
    /// rule is applied, and the facet values are validated.
    /// </summary>
    private void ParseRestriction(XsdSimpleType type, IXdmNode restriction)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        type.variety = XsdVariety.Atomic;
        string? baseRef = XsdNodes.Attr(restriction, "base");
        if (baseRef != null)
        {
            XsdSimpleType @base = this.c.ResolveSimpleType(restriction, baseRef);
            if (this.open.ContainsKey(@base))
                throw Circular();
            CheckSimpleFinal(@base, XsdDerivation.Restriction);
            LinkBase(type, @base);
        }
        else
        {
            IXdmNode? inline = XsdNodes.FirstXSChild(restriction, "simpleType");
            if (inline == null)
                throw XsdCompiler.Invalid("", "restriction without a base");
            XsdSimpleType @base = new XsdSimpleType();
            ParseSimpleTypeInto(@base, inline);
            LinkBase(type, @base);
        }
        RestrictSimple(type, restriction);
    }

    /// <summary>
    /// go-xslt <code>restrictSimple</code>: make a type that is already linked to
    /// its base the restriction of it by the facets of an xs:restriction - of a
    /// simple type or of simple content. A restriction of a non-built-in list or
    /// union takes over the variety and the item type or member list of its
    /// base (a union is then closed, see ._closeUnion); otherwise the
    /// type is atomic. Then the facets are parsed, the enumeration values are
    /// normalised with the white space of the base, the facets are checked for
    /// consistency with the base chain and their values against the base, the
    /// xs:NOTATION rule is applied, and the facet values are validated.
    /// </summary>
    internal void RestrictSimple(XsdSimpleType type, IXdmNode restriction)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        type.variety = XsdVariety.Atomic;
        if (!type.baseBuiltin && type.@base != null)
            switch (type.@base.variety)
            {
                case XsdVariety.List:
                    type.variety = XsdVariety.List;
                    type.item = type.@base.item;
                    break;
                case XsdVariety.Union:
                    type.variety = XsdVariety.Union;
                    type.members = type.@base.members;
                    // The inline base union(aType, ...) of a type still being parsed
                    // just handed aType itself back as a member
                    CloseUnion(type);
                    break;
                default:
                    break;
            }
        ParseFacets(type, restriction);
        if (type.variety != XsdVariety.Union && type.facets.hasEnum)
        {
            // The values are those of the base type, white space normalised as it
            // says (Datatypes 4.3.5.2): "a  b" of an xs:token is "a b"
            string ws = XsdWhiteSpace.PrimitiveWhiteSpace(type.ResolvePrim(), type.variety);
            if (type.@base != null)
                ws = type.@base.EffectiveWhiteSpace();
            List<string> enums = type.facets.enumeration;
            for (int i = 0; i < enums.Count; i++)
                enums.Set(i, XsdWhiteSpace.Apply(ws, enums[i]));
        }
        CheckFacetConsistency(type, this.c.version);
        CheckFacetLiterals(type, restriction, this.c.version);
        CheckNotationUsable(type);
        XsdFacetValidator.ValidateFacetValues(type, this.c.version);
    }

    /// <summary>
    /// Fill a list type from its xs:list. The item type is the one named by
    /// <code>itemType</code> or the inline xs:simpleType. It must not be a list
    /// (cos-list-of-atomic) and, in 1.1, not an ur-type. A named item type also
    /// must not be a type still being parsed (circular derivation), must allow
    /// derivation by list in its {final}, and is subject to the xs:NOTATION rule;
    /// an unresolved name is kept as the absent type without these checks.
    /// </summary>
    private void ParseList(XsdSimpleType type, IXdmNode list)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        type.variety = XsdVariety.List;
        string? itemRef = XsdNodes.Attr(list, "itemType");
        if (itemRef != null)
        {
            IXsdType resolved = this.c.ResolveTypeTolerant(list, itemRef);
            if (!(resolved is XsdSimpleType item2))
                throw XsdCompiler.Invalid("", "expected a simple type, got complex " + itemRef);
            if (item2 != XsdSimpleType.Absent)
            {
                if (this.open.ContainsKey(item2))
                    throw Circular();
                CheckNotationUsable(item2);
                CheckSimpleFinal(item2, XsdDerivation.List);
                if (HoldsList(item2))
                    throw XsdCompiler.Invalid("cos-list-of-atomic", "a list's item type must be atomic or a union (not a list)");
                // Nor is an ur-type a legal item2 type (1.1)
                if (this.c.IsXsd11 && item2.IsURType)
                    throw XsdCompiler.Invalid("cos-list-of-atomic", "an ur-type is not a valid list item type");
            }
            type.item = item2;
            return;
        }
        IXdmNode? inline = XsdNodes.FirstXSChild(list, "simpleType");
        if (inline == null)
            throw XsdCompiler.Invalid("", "list without an item type");
        XsdSimpleType item = new XsdSimpleType();
        ParseSimpleTypeInto(item, inline);
        if (HoldsList(item))
            throw XsdCompiler.Invalid("cos-list-of-atomic", "a list's item type must be atomic or a union (not a list)");
        if (this.c.IsXsd11 && item.IsURType)
            throw XsdCompiler.Invalid("cos-list-of-atomic", "an ur-type is not a valid list item type");
        type.item = item;
    }

    /// <summary>
    /// Fill a union type from its xs:union: first the types named by
    /// <code>memberTypes</code> in order, then the inline xs:simpleType children.
    /// A named member with an undeclared prefix fails src-resolve; one still
    /// being parsed is a circular derivation, except for a cycle through unions
    /// only in 1.0, which ._closeUnion resolves; in 1.1 an ur-type is
    /// no valid member; and its {final} must allow derivation by union. A union
    /// without any member is invalid.
    /// </summary>
    private void ParseUnion(XsdSimpleType type, IXdmNode union)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        type.variety = XsdVariety.Union;
        string? memberTypes = XsdNodes.Attr(union, "memberTypes");
        if (memberTypes != null)
            foreach (string @ref in XsdLexHelper.XmlFields(memberTypes))
            {
                // src-resolve: a QName with an undeclared prefix does not resolve
                int i = @ref.IndexOf(':');
                if (i > 0 && XsdNodes.LookupPrefix(union, @ref[0..i]) == null)
                    throw XsdCompiler.Invalid("src-resolve", "undefined namespace prefix in " + XsdLexHelper.Quote(@ref));
                XsdSimpleType member = this.c.ResolveSimpleType(union, @ref);
                // A member still being parsed is an enclosing type: through a
                // restriction or list that is a circular derivation; a pure-union
                // cycle is cos-no-circular-unions in 1.1 and _closeUnion's in 1.0
                string? openKind = this.open.GetValueOrDefault(member);
                if (openKind != null && (!"union".Equals(openKind) || this.c.IsXsd11))
                    throw Circular();
                // XSD 1.1: the ur-types may not be union members
                if (this.c.IsXsd11 && member.IsURType)
                    throw XsdCompiler.Invalid("", @ref + " is not a valid union member type");
                // A bare xs:NOTATION member is legal; the enumeration rule applies
                // where a type is used
                CheckSimpleFinal(member, XsdDerivation.Union);
                type.members.Add(member);
            }
        foreach (var child in XsdNodes.Children(union))
            if (XsdNodes.IsXS(child, "simpleType"))
            {
                XsdSimpleType member = new XsdSimpleType();
                ParseSimpleTypeInto(member, child);
                type.members.Add(member);
            }
        if (type.members.Count == 0)
            throw XsdCompiler.Invalid("", "union without members");
        CloseUnion(type);
    }

    /// <summary>
    /// go-xslt <code>checkSimpleFinal</code>: a derivation from a simple type
    /// whose {final} forbids that method is invalid.
    /// </summary>
    internal static void CheckSimpleFinal(XsdSimpleType? @base, string method)
    {
        if (@base != null && @base.final.Contains(method))
            throw XsdCompiler.Invalid("st-props-correct.3", "derivation by " + method + " from " + @base.name + " is forbidden by its final");
    }

    /// <summary>
    /// go-xslt <code>linkBase</code>: a bare built-in base collapses into
    /// XsdSimpleType.m_ePrim; anything else becomes the base link.
    /// </summary>
    internal static void LinkBase(XsdSimpleType type, XsdSimpleType @base)
    {
        if (@base.baseBuiltin &&
            @base.@base == null &&
                @base.name.IsZero &&
                !@base.facets.Any() &&
                    @base.assertions.Count == 0 &&
                @base.variety == XsdVariety.Atomic)
        {
            type.baseBuiltin = true;
            type.prim = @base.prim;
            return;
        }
        type.@base = @base;
    }

    /// <summary>
    /// go-xslt <code>checkNotationUsable</code>: xs:NOTATION may only be used
    /// through a restriction that pins it down with an enumeration facet; applies
    /// where a type is used as an element/attribute type or list item type.
    /// </summary>
    internal void CheckNotationUsable(XsdSimpleType? type)
    {
        CheckNotationUsableImpl(type, 0, new(ReferenceEqualityComparer.Instance));
    }

    /// <summary>
    /// go-xslt <code>parseFacets</code>: read the facet children of an
    /// xs:restriction into the type's own facet set (the facets of this
    /// restriction step only). Attribute declarations, attribute groups,
    /// attribute wildcards and xs:assert of a simpleContent restriction are
    /// skipped, as are xs:annotation and the inline xs:simpleType. Every facet
    /// except pattern, enumeration and assertion may appear at most once. The
    /// patterns of the step are checked for XSD regular expression syntax and
    /// compiled as one group (their sources kept when documentation is kept);
    /// enumeration values are also stored as expanded QNames, resolved with the
    /// facet element's namespace bindings; length, minLength, maxLength and
    /// fractionDigits must be non-negative integers and totalDigits a positive
    /// one; xs:assertion is a facet in 1.1 only. A facet with
    /// <code>fixed="true"</code> (or <code>1</code>) is recorded as fixed. The
    /// consistency of the values with the base is not checked here.
    /// </summary>
    internal void ParseFacets(XsdSimpleType type, IXdmNode restriction)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdPattern> patternGroup = new();
        List<string> patternSrc = new();
        HashSet<string> seen = new();
        XsdFacetSet facets = type.facets;
        // The namespaces in scope at the restriction, for the enumeration entries
        // that declare none themselves; created with the first entry
        IXdmNode? restrictionScope = null;
        foreach (var f in XsdNodes.Children(restriction))
        {
            if (!XsdNodes.IsXSElement(f))
                continue;
            string local = XsdNodes.LocalName(f);
            // Attribute uses and asserts of a simpleContent restriction are parsed
            // separately
            switch (local)
            {
                case "attribute":
                case "attributeGroup":
                case "anyAttribute":
                case "assert":
                    continue;
                default:
                    break;
            }
            // A single-valued facet may appear at most once
            switch (local)
            {
                case "annotation":
                case "simpleType":
                case "pattern":
                case "enumeration":
                case "assertion":
                    break;
                default:
                    if (!seen.Add(local))
                        throw XsdCompiler.Invalid("", "facet xs:" + local + " specified more than once");
                    break;
            }
            string val = XsdNodes.AttrOrEmpty(f, "value");
            switch (local)
            {
                case "annotation":
                case "simpleType":
                    break;
                case "pattern":
                {
                    // An XSD-invalid pattern makes the schema invalid
                    XsdPattern.ValidateSyntax(val, this.c.version);
                    patternGroup.Add(XsdPattern.Compile(val, this.c.version));
                    if (this.c.keepDocs)
                        patternSrc.Add(val);
                    break;
                }
                case "enumeration":
                    facets.enumeration.Add(val);
                    // Expanded where the facet element's namespace bindings are in hand
                    facets.enumQName.Add(XsdNodes.ResolveQName(f, val).ToString());
                    if (f.HasDeclaredNamespaces)
                        facets.enumScope.Add(XsdNodes.NamespaceScopeOf(f));
                    else
                    {
                        if (restrictionScope == null)
                            restrictionScope = XsdNodes.NamespaceScopeOf(restriction);
                        facets.enumScope.Add(restrictionScope);
                    }
                    facets.hasEnum = true;
                    break;
                case "minInclusive":
                    facets.minIncl = val;
                    facets.hasMinIncl = true;
                    break;
                case "maxInclusive":
                    facets.maxIncl = val;
                    facets.hasMaxIncl = true;
                    break;
                case "minExclusive":
                    facets.minExcl = val;
                    facets.hasMinExcl = true;
                    break;
                case "maxExclusive":
                    facets.maxExcl = val;
                    facets.hasMaxExcl = true;
                    break;
                case "length":
                case "minLength":
                case "maxLength":
                case "fractionDigits":
                {
                    int n = XsdLexHelper.NonNegInt(val);
                    if (n < 0)
                        throw XsdCompiler.Invalid("", "facet xs:" + local + " has an invalid value " + XsdLexHelper.Quote(val));
                    switch (local)
                    {
                        case "length":
                            facets.length = n;
                            facets.hasLength = true;
                            break;
                        case "minLength":
                            facets.minLength = n;
                            facets.hasMinLength = true;
                            break;
                        case "maxLength":
                            facets.maxLength = n;
                            facets.hasMaxLength = true;
                            break;
                        default:
                            facets.fractionDigits = n;
                            facets.hasFractionDigits = true;
                            break;
                    }
                    break;
                }
                case "totalDigits":
                {
                    // totalDigits must be a positiveInteger
                    int n = XsdLexHelper.NonNegInt(val);
                    if (n < 1)
                        throw XsdCompiler.Invalid("", "facet xs:totalDigits has an invalid value " + XsdLexHelper.Quote(val));
                    facets.totalDigits = n;
                    facets.hasTotalDigits = true;
                    break;
                }
                case "whiteSpace":
                    // xs:NMTOKEN: the white space around the value does not count
                    facets.whiteSpace = XsdWhiteSpace.CollapseText(val);
                    break;
                case "explicitTimezone":
                    // The XSD 1.1 facet; 1.0 has no such facet
                    if (!this.c.IsXsd11)
                        throw XsdCompiler.Invalid("", "unknown facet xs:explicitTimezone");
                    facets.explicitTZ = XsdWhiteSpace.CollapseText(val);
                    break;
                case "assertion":
                    // The XSD 1.1 assertion facet; 1.0 has no such facet
                    if (!this.c.IsXsd11)
                        throw XsdCompiler.Invalid("", "unknown facet xs:assertion");
                    type.assertions.Add(this.c.components.ParseAssert(f));
                    break;
                default:
                    throw XsdCompiler.Invalid("", "unknown facet xs:" + local);
            }
            // A facet declared fixed="true" pins its value for every further step
            string? @fixed = XsdNodes.Attr(f, "fixed");
            if (@fixed != null)
            {
                string fix = XsdWhiteSpace.CollapseText(@fixed);
                if ("true".Equals(fix) || "1".Equals(fix))
                    facets.@fixed.Add(local);
            }
        }
        if (patternGroup.Count != 0)
        {
            facets.patterns = new();
            facets.patterns.Add(patternGroup);
            if (this.c.keepDocs)
            {
                facets.patternSrc = new();
                facets.patternSrc.Add(patternSrc);
            }
        }
    }

    /// <summary>
    /// go-xslt <code>parseSimpleTypeInto</code>: fill a simple type from an
    /// xs:simpleType element.
    /// </summary>
    internal void ParseSimpleTypeInto(XsdSimpleType type, IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        this.c.EnterNesting();
        try
        {
            CheckSimpleTypeStructure(node);
            type.declared = true;
            type.docs = this.c.DocsOf(node);
            string? final = XsdNodes.Attr(node, "final");
            if (final != null)
                type.final = XsdDerivation.ParseBlockSet(final);
            else
                if (this.c.finalDefault.Length != 0)
                    type.final = XsdDerivation.ParseBlockSet(this.c.finalDefault);
            IXdmNode? restriction = XsdNodes.FirstXSChild(node, "restriction");
            if (restriction != null)
            {
                this.open[type] = "restriction";
                ParseRestriction(type, restriction);
                return;
            }
            IXdmNode? list = XsdNodes.FirstXSChild(node, "list");
            if (list != null)
            {
                this.open[type] = "list";
                ParseList(type, list);
                return;
            }
            IXdmNode? union = XsdNodes.FirstXSChild(node, "union");
            if (union != null)
            {
                this.open[type] = "union";
                ParseUnion(type, union);
                return;
            }
            throw XsdCompiler.Invalid("", "simpleType without restriction/list/union");
        }
        finally
        {
            this.open.Remove(type);
            this.c.LeaveNesting();
        }
    }
}
