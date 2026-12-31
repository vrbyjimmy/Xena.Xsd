// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Constraining facets (go-xslt <code>facets.go</code>): the compile-time check
/// of facet values against the base type, and the facet checks of a value. The
/// narrowing rules between a restriction step and its base
/// (<code>checkFacetConsistency</code> in go-xslt <code>loader.go</code>) are
/// part of the loader (XsdSimpleTypeParser).
/// </summary>
sealed class XsdFacetValidator
{
    /// <summary>The outcome of ordering a value against a bound.</summary>
    private sealed record BoundOrder(int C, bool Ok, bool Incomparable)
    {}

    /// <summary>
    /// A bounding facet's value: its lexical, whitespace-collapsed like that of
    /// every ordered primitive (the facet's value is in the base type's value
    /// space), and its value cast to the primitive.
    /// </summary>
    internal sealed record Bound(string Lexical, XdmAtomic? Value)
    {
        internal static Bound Of(string rawBound, AtomicType prim)
        {
            string bound = XsdWhiteSpace.CollapseText(rawBound);
            return new Bound(bound, XsdValueCompare.CastOrNull(bound, prim));
        }
    }

    /// <summary>
    /// The bounding facets of one facet set cast once to the primitive of its
    /// type (kept in ()), so that a
    /// value is not compared with a bound that is collapsed and cast again for
    /// every value.
    /// </summary>
    internal sealed record BoundValues(Bound? MinIncl, Bound? MaxIncl, Bound? MinExcl, Bound? MaxExcl)
    {
        internal static BoundValues? Of(XsdFacetSet facets, AtomicType prim)
        {
            if (!(facets.hasMinIncl || facets.hasMaxIncl || facets.hasMinExcl || facets.hasMaxExcl))
                return null;
            return new BoundValues(facets.hasMinIncl ? Bound.Of(facets.minIncl, prim) : null, facets.hasMaxIncl ? Bound.Of(facets.maxIncl, prim) : null, facets.hasMinExcl ? Bound.Of(facets.minExcl, prim) : null, facets.hasMaxExcl ? Bound.Of(facets.maxExcl, prim) : null);
        }
    }

    private static readonly XsdFacetValidator Instance = new XsdFacetValidator();

    private XsdFacetValidator()
    {}

    private static bool IsDateTimePrim(AtomicType prim)
    {
        switch (prim)
        {
            case AtomicType.DateTime:
            case AtomicType.DateTimeStamp:
            case AtomicType.Date:
            case AtomicType.Time:
            case AtomicType.GYear:
            case AtomicType.GYearMonth:
            case AtomicType.GMonth:
            case AtomicType.GMonthDay:
            case AtomicType.GDay:
                return true;
            default:
                return false;
        }
    }

    private static bool BoundsApplicable(AtomicType prim)
    {
        return prim.IsNumeric || prim.IsDateTimeFamily || prim.IsDurationFamily;
    }

    private static bool LengthFacetAllowed(AtomicType prim)
    {
        return prim.IsStringFamily ||
            prim == AtomicType.AnyUri ||
            prim.IsBinary ||
            prim == AtomicType.QName ||
            prim == AtomicType.Notation ||
            prim == AtomicType.AnyAtomicType;
    }

    private static bool DigitsApplicable(AtomicType prim)
    {
        return prim == AtomicType.Decimal || prim.IsIntegerFamily;
    }

    private static bool LengthApplies(AtomicType prim)
    {
        return prim.IsStringFamily || prim == AtomicType.AnyUri || prim.IsBinary;
    }

    private static bool LexicalHasTZ(string value)
    {
        string s = JavaText.Strip(value);
        int n = s.Length;
        if (n > 0 && s[n - 1] == 'Z')
            return true;
        if (n < 6)
            return false;
        char sign = s[n - 6];
        return (sign == '+' || sign == '-') &&
            IsDigit(s[n - 5]) &&
            IsDigit(s[n - 4]) &&
            s[n - 3] == ':' &&
            IsDigit(s[n - 2]) &&
            IsDigit(s[n - 1]);
    }

    private static bool IsDigit(char c)
    {
        return c >= '0' && c <= '9';
    }

    private static int ValueLength(string value, AtomicType prim)
    {
        switch (prim)
        {
            case AtomicType.HexBinary:
                return DropSpace(value).Length / 2;
            case AtomicType.Base64Binary:
            {
                string s = DropSpace(value);
                int end = s.Length;
                int n = end / 4 * 3;
                while (end > 0 && s[end - 1] == '=')
                {
                    n--;
                    end--;
                }
                return n;
            }
            default:
                return Arith.CodePointCount(value);
        }
    }


    private static string DropSpace(string value)
    {
        StringBuilder sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (!XsdLexical.IsXmlWhitespace(c))
                sb.Append(c);
        }
        return sb.ToString();
    }


    private static int[] CountDigits(string value)
    {
        string v = JavaText.Strip(value);
        int start = 0;
        while (start < v.Length && (v[start] == '+' || v[start] == '-'))
            start++;
        v = v[start..];
        string @int = v;
        string frac = "";
        int dot = v.IndexOf('.');
        if (dot >= 0)
        {
            @int = v[0..dot];
            frac = v[(dot + 1)..];
        }
        int intStart = 0;
        while (intStart < @int.Length && @int[intStart] == '0')
            intStart++;
        @int = @int[intStart..];
        int fracEnd = frac.Length;
        while (fracEnd > 0 && frac[fracEnd - 1] == '0')
            fracEnd--;
        frac = frac[0..fracEnd];
        return new int[] { @int.Length + frac.Length, frac.Length };
    }

    /// <summary>
    /// Compare two lexicals cast to the primitive (go-xslt
    /// <code>compareLexicals</code>).
    /// </summary>
    private static int? CompareLexicals(string aText, string bText, AtomicType prim)
    {
        XdmAtomic? a = XsdValueCompare.CastOrNull(JavaText.Strip(aText), prim);
        XdmAtomic? b = XsdValueCompare.CastOrNull(JavaText.Strip(bText), prim);
        if (a == null || b == null)
            return null;
        return XsdValueCompare.Compare(a, b);
    }

    /// <summary>
    /// Compare the value with a bound. Datatypes D.2.1 (timeOnTimeline): with
    /// exactly one side timezoned, the other is compared with both extreme
    /// offsets imputed; if that changes the result, the pair is incomparable. A
    /// numeric NaN and two durations without an order (Datatypes 3.3.6.1) are
    /// incomparable as well.
    /// </summary>
    private static BoundOrder Order(string valueText, XdmAtomic value, Bound boundValue, AtomicType prim)
    {
        string boundText = boundValue.Lexical;
        XdmAtomic? bound = boundValue.Value;
        if (bound == null)
            return new BoundOrder(0, false, false);
        if (prim.IsDateTimeFamily)
        {
            bool valueTZ = LexicalHasTZ(valueText);
            bool boundTZ = LexicalHasTZ(boundText);
            if (valueTZ != boundTZ)
            {
                int? lo;
                int? hi;
                if (valueTZ)
                {
                    lo = CompareLexicals(valueText, boundText + "+14:00", prim);
                    hi = CompareLexicals(valueText, boundText + "-14:00", prim);
                }
                else
                {
                    lo = CompareLexicals(valueText + "+14:00", boundText, prim);
                    hi = CompareLexicals(valueText + "-14:00", boundText, prim);
                }
                if (lo != null && hi != null)
                {
                    if (lo.Value != hi.Value)
                        return new BoundOrder(0, false, true);
                    return new BoundOrder(lo.Value, true, false);
                }
            }
        }
        int? c = XsdValueCompare.Compare(value, bound);
        if (c == null)
        {
            // NaN leaves two numeric values unordered, and durations are only
            // partially ordered (P1M and P30D): an incomparable value fails a bound
            if (prim.IsNumeric || prim.IsDurationFamily)
                return new BoundOrder(0, false, true);
            return new BoundOrder(0, false, false);
        }
        return new BoundOrder(c.Value, true, false);
    }

    /// <summary>
    /// Reject a lower bound greater than the upper bound (an empty value space),
    /// comparing the cast bound values exactly.
    /// </summary>
    private static void CheckBoundOrder(XsdFacetSet facets, AtomicType prim)
    {
        string loText = facets.minIncl;
        bool loSet = facets.hasMinIncl;
        bool loExcl = false;
        if (facets.hasMinExcl)
        {
            loText = facets.minExcl;
            loSet = true;
            loExcl = true;
        }
        string hiText = facets.maxIncl;
        bool hiSet = facets.hasMaxIncl;
        bool hiExcl = false;
        if (facets.hasMaxExcl)
        {
            hiText = facets.maxExcl;
            hiSet = true;
            hiExcl = true;
        }
        if (!loSet || !hiSet)
            return;
        XdmAtomic? lo = XsdValueCompare.CastOrNull(XsdWhiteSpace.CollapseText(loText), prim);
        XdmAtomic? hi = XsdValueCompare.CastOrNull(XsdWhiteSpace.CollapseText(hiText), prim);
        if (lo == null || hi == null)
            return;
        int? cmp = XsdValueCompare.Compare(lo, hi);
        if (cmp == null)
            return;
        var c = cmp.Value;
        // minExclusive may equal maxExclusive (Datatypes 4.3.8.4)
        if (c > 0 || (c == 0 && loExcl != hiExcl))
            throw XsdCompiler.Invalid("", "lower bound " +
                XsdLexHelper.Quote(loText) +
                " exceeds upper bound " +
                XsdLexHelper.Quote(hiText));
    }

    /// <summary>
    /// Compare two lexicals by value for a value-based enumeration with
    /// XdmAtomic): numbers, date/time
    /// values, durations, booleans and the octets of hexBinary and base64Binary.
    /// For the other types (whose values are their normalised strings, or need a
    /// namespace context) and for values that do not cast or are not equal (NaN,
    /// which is identical to itself) fall back to lexical equality.
    /// </summary>
    private static bool ValueEqual(string value, string @enum, AtomicType prim)
    {
        if (prim.IsNumeric ||
            prim.IsDateTimeFamily ||
            prim.IsDurationFamily ||
            prim.IsBinary ||
            prim == AtomicType.Boolean)
        {
            XdmAtomic? a = XsdValueCompare.CastOrNull(value, prim);
            XdmAtomic? b = XsdValueCompare.CastOrNull(@enum, prim);
            if (a != null && b != null && XsdValueCompare.IsEqual(a, b))
                return true;
        }
        return value.Equals(@enum);
    }


    internal static XsdInvalidException EnumerationError(string value)
    {
        return XsdCompiler.Invalid("cvc-enumeration-valid", "value " + XsdLexHelper.Quote(value) + " is not in the enumeration");
    }

    /// <summary>
    /// Check the length, minLength and maxLength facets of an atomic value
    /// (Datatypes 4.3.1 to 4.3.3). The length is measured in characters (Unicode
    /// code points), or in octets for hexBinary and base64Binary. On any other
    /// primitive (QName, NOTATION, ...) the facets are taken as satisfied. A no-op
    /// if none of the three facets is set.
    /// </summary>
    private static void CheckLength(XsdFacetSet facets, string value, AtomicType prim)
    {
        if (!facets.hasLength && !facets.hasMinLength && !facets.hasMaxLength)
            return;
        // The length family is only measured for the string family, anyURI and the
        // binary types; on other primitives the facet has no character-length
        // meaning and is treated as satisfied
        if (!LengthApplies(prim))
            return;
        int n = ValueLength(value, prim);
        if (facets.hasLength && n != facets.length)
            throw XsdCompiler.Invalid("cvc-length-valid", "length " + n + " != " + facets.length);
        if (facets.hasMinLength && n < facets.minLength)
            throw XsdCompiler.Invalid("cvc-minLength-valid", "length " + n + " < " + facets.minLength);
        if (facets.hasMaxLength && n > facets.maxLength)
            throw XsdCompiler.Invalid("cvc-maxLength-valid", "length " + n + " > " + facets.maxLength);
    }

    /// <summary>
    /// Check the four bounding facets (Datatypes 4.3.7 to 4.3.10): the value is
    /// cast to the primitive and ordered against each bound that is set with
    /// ._order. A pair that is incomparable (a date/time with and one
    /// without a timezone whose order depends on the imputed offset, a numeric
    /// NaN, or two durations such as P1M and P30D) fails the bound; a bound
    /// that cannot be cast or ordered otherwise passes. A no-op if no bound is
    /// set.
    /// </summary>
    private static void CheckBounds(XsdFacetSet facets, BoundValues? cachedBounds, string valueText, AtomicType prim)
    {
        if (!(facets.hasMinIncl || facets.hasMaxIncl || facets.hasMinExcl || facets.hasMaxExcl))
            return;
        // Fast path: the bounds cast at the end of compilation; a type without a
        // validation cache casts them here
        BoundValues? bounds = cachedBounds != null ? cachedBounds : BoundValues.Of(facets, prim);
        XdmAtomic? value = XsdValueCompare.CastOrNull(valueText, prim);
        if (value == null)
            throw XsdCompiler.Invalid("cvc-datatype-valid", XsdLexHelper.Quote(valueText) + " is not a valid " + prim.QualifiedName);
        if (facets.hasMinIncl)
        {
            BoundOrder order = Order(valueText, value, bounds!.MinIncl!, prim);
            if (order.Incomparable || (order.Ok && order.C < 0))
                throw XsdCompiler.Invalid("cvc-minInclusive-valid", XsdLexHelper.Quote(valueText) + " < minInclusive " + facets.minIncl);
        }
        if (facets.hasMaxIncl)
        {
            BoundOrder order = Order(valueText, value, bounds!.MaxIncl!, prim);
            if (order.Incomparable || (order.Ok && order.C > 0))
                throw XsdCompiler.Invalid("cvc-maxInclusive-valid", XsdLexHelper.Quote(valueText) + " > maxInclusive " + facets.maxIncl);
        }
        if (facets.hasMinExcl)
        {
            BoundOrder order = Order(valueText, value, bounds!.MinExcl!, prim);
            if (order.Incomparable || (order.Ok && order.C <= 0))
                throw XsdCompiler.Invalid("cvc-minExclusive-valid", XsdLexHelper.Quote(valueText) + " <= minExclusive " + facets.minExcl);
        }
        if (facets.hasMaxExcl)
        {
            BoundOrder order = Order(valueText, value, bounds!.MaxExcl!, prim);
            if (order.Incomparable || (order.Ok && order.C >= 0))
                throw XsdCompiler.Invalid("cvc-maxExclusive-valid", XsdLexHelper.Quote(valueText) + " >= maxExclusive " + facets.maxExcl);
        }
    }

    /// <summary>
    /// Check the totalDigits and fractionDigits facets (Datatypes 4.3.11 and
    /// 4.3.12) on the lexical form: leading zeros of the integer part and
    /// trailing zeros of the fraction do not count, so <code>"0.050"</code> has
    /// two total and two fraction digits. A no-op if neither facet is set.
    /// </summary>
    private static void CheckDigits(XsdFacetSet facets, string value)
    {
        if (!facets.hasTotalDigits && !facets.hasFractionDigits)
            return;
        int[] count = CountDigits(value);
        if (facets.hasTotalDigits && count[0] > facets.totalDigits)
            throw XsdCompiler.Invalid("cvc-totalDigits-valid", count[0] + " total digits > " + facets.totalDigits);
        if (facets.hasFractionDigits && count[1] > facets.fractionDigits)
            throw XsdCompiler.Invalid("cvc-fractionDigits-valid", count[1] + " fraction digits > " + facets.fractionDigits);
    }

    /// <summary>
    /// go-xslt <code>validateFacetValues</code>: the facets declared at this
    /// restriction step must be applicable to the type and their values valid
    /// (e.g. a maxInclusive that is a valid value of the base, a length on a
    /// type that has one, bounds in order). Called by the loader after a simple
    /// type restriction is parsed.
    /// </summary>
    internal static void ValidateFacetValues(XsdSimpleType type, XsdVersion version)
    {
        XsdFacetSet f = type.facets;
        bool hasLen = f.hasLength || f.hasMinLength || f.hasMaxLength;
        bool hasBound = f.hasMinIncl || f.hasMaxIncl || f.hasMinExcl || f.hasMaxExcl;
        bool hasDigits = f.hasTotalDigits || f.hasFractionDigits;

        if (f.explicitTZ.Length != 0)
        {
            // 4.3.14: value vocabulary and applicability (only the date/time
            // primitives, atomic variety)
            switch (f.explicitTZ)
            {
                case "optional":
                case "required":
                case "prohibited":
                    break;
                default:
                    throw XsdCompiler.Invalid("", "invalid explicitTimezone value " + XsdLexHelper.Quote(f.explicitTZ));
            }
            if (type.variety != XsdVariety.Atomic || !IsDateTimePrim(type.ResolvePrim()))
                throw XsdCompiler.Invalid("", "explicitTimezone is not applicable here");
        }
        switch (type.variety)
        {
            case XsdVariety.List:
                if (hasBound || hasDigits)
                    throw XsdCompiler.Invalid("", "bound/digit facets are not applicable to a list type");
                break;
            case XsdVariety.Union:
                if (hasLen || hasBound || hasDigits || f.whiteSpace.Length != 0)
                    throw XsdCompiler.Invalid("", "length/bound/digit/whiteSpace facets are not applicable to a union type");
                break;
            default:
            {
                // Atomic
                AtomicType prim = type.ResolvePrim();
                if (hasLen && !LengthFacetAllowed(prim))
                    throw XsdCompiler.Invalid("", "length facets are not applicable to " + prim.QualifiedName);
                // Datatypes 1.0 3.2.2.3, 1.1 3.3.2.3: xs:boolean has only pattern (and
                // assertions)
                if (f.hasEnum && prim == AtomicType.Boolean)
                    throw XsdCompiler.Invalid("", "the enumeration facet is not applicable to " + prim.QualifiedName);
                if (hasBound && !BoundsApplicable(prim))
                    throw XsdCompiler.Invalid("", "bound facets are not applicable to " + prim.QualifiedName);
                if (hasDigits && !DigitsApplicable(prim))
                    throw XsdCompiler.Invalid("", "digit facets are not applicable to " + prim.QualifiedName);
                // xs:integer (and every type derived from it) fixes fractionDigits at
                // {value 0, fixed true}, so any fractionDigits > 0 in the integer
                // family is invalid
                if (f.hasFractionDigits && f.fractionDigits > 0 && prim.IsIntegerFamily)
                    throw XsdCompiler.Invalid("", "fractionDigits must be 0 for integer-derived type " + prim.QualifiedName);
                if (f.hasMinIncl)
                    CheckBoundValue(prim, f.minIncl, version);
                if (f.hasMaxIncl)
                    CheckBoundValue(prim, f.maxIncl, version);
                if (f.hasMinExcl)
                    CheckBoundValue(prim, f.minExcl, version);
                if (f.hasMaxExcl)
                    CheckBoundValue(prim, f.maxExcl, version);
                if (f.hasEnum)
                {
                    string ws = type.EffectiveWhiteSpace();
                    foreach (string @enum in f.enumeration)
                    {
                        try
                        {
                            XsdSimpleTypeValidator.CheckPrimitiveLexical(prim, XsdWhiteSpace.Apply(ws, @enum), version);
                        }
                        catch (XsdInvalidException)
                        {
                            throw XsdCompiler.Invalid("", "invalid enumeration value " +
                                XsdLexHelper.Quote(@enum) +
                                " for " +
                                prim.QualifiedName);
                        }
                        // XSD 1.0 constrained xs:anyURI to RFC 2396 URI references; 1.1
                        // dropped the constraint
                        if (version == XsdVersion.V10 &&
                            prim == AtomicType.AnyUri &&
                            !XsdLexHelper.ValidAnyURI10(XsdWhiteSpace.CollapseText(@enum)))
                            throw XsdCompiler.Invalid("", "enumeration value " +
                                XsdLexHelper.Quote(@enum) +
                                " is not a valid RFC 2396 URI reference");
                    }
                }
                CheckBoundOrder(f, prim);
                break;
            }
        }

        // Mutual consistency (independent of variety)
        if (f.hasMinIncl && f.hasMinExcl)
            throw XsdCompiler.Invalid("", "minInclusive and minExclusive are mutually exclusive");
        if (f.hasMaxIncl && f.hasMaxExcl)
            throw XsdCompiler.Invalid("", "maxInclusive and maxExclusive are mutually exclusive");
        // length with minLength/maxLength: decided in checkFacetConsistency, where
        // the base chain is visible
        if (f.hasMinLength && f.hasMaxLength && f.minLength > f.maxLength)
            throw XsdCompiler.Invalid("", "minLength exceeds maxLength");
        if (f.hasTotalDigits && f.hasFractionDigits && f.fractionDigits > f.totalDigits)
            throw XsdCompiler.Invalid("", "fractionDigits exceeds totalDigits");
    }

    /// <summary>
    /// A bounding facet value must be in the lexical space of the primitive
    /// (checked on its collapsed form); the stricter check against the base type
    /// happens in the loader.
    /// </summary>
    private static void CheckBoundValue(AtomicType prim, string bound, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.CheckPrimitiveLexical(prim, XsdWhiteSpace.CollapseText(bound), version);
        }
        catch (XsdInvalidException)
        {
            throw XsdCompiler.Invalid("", "invalid facet value " + XsdLexHelper.Quote(bound) + " for " + prim.QualifiedName);
        }
    }

    /// <summary>
    /// go-xslt <code>facetSet.checkIn</code>: check a normalised value against the
    /// facets of one restriction step.
    /// 
    /// The facets are checked in this order and the first violation is thrown:
    /// pattern and enumeration, length family, the bounds, explicitTimezone
    /// (only on the date/time primitives: <code>required</code> needs a timezone
    /// in the lexical, <code>prohibited</code> forbids one,
    /// <code>optional</code> checks nothing), then totalDigits/fractionDigits.
    /// </summary>
    internal static void CheckIn(XsdFacetSet facets, BoundValues? bounds, string value, AtomicType prim, IXdmNode? at)
    {
        CheckPatternEnumIn(facets, value, prim, at);
        CheckLength(facets, value, prim);
        CheckBounds(facets, bounds, value, prim);
        if (facets.explicitTZ.Length != 0 && IsDateTimePrim(prim))
        {
            bool has = LexicalHasTZ(value);
            switch (facets.explicitTZ)
            {
                case "required":
                    if (!has)
                        throw XsdCompiler.Invalid("cvc-explicitTimezone-valid", "value " + XsdLexHelper.Quote(value) + " must carry a timezone");
                    break;
                case "prohibited":
                    if (has)
                        throw XsdCompiler.Invalid("cvc-explicitTimezone-valid", "value " + XsdLexHelper.Quote(value) + " must not carry a timezone");
                    break;
                default:
                    break;
            }
        }
        CheckDigits(facets, value);
    }

    /// <summary>
    /// go-xslt <code>facetSet.checkPatternEnum</code>: only the pattern and
    /// enumeration facets (the bridge uses it).
    /// </summary>
    internal static void CheckPatternEnum(XsdFacetSet facets, string value, AtomicType prim)
    {
        CheckPatternEnumIn(facets, value, prim, null);
    }

    /// <summary>
    /// The pattern facets of one restriction step: the value must match at least
    /// one alternative in every group (base patterns are a separate group,
    /// checked at that level, so AND across levels). Patterns always constrain
    /// the lexical form.
    /// </summary>
    internal static void CheckPatternIn(XsdFacetSet facets, string value)
    {
        foreach (var group in facets.patterns)
        {
            bool ok = false;
            foreach (var pattern in group)
                if (pattern.Matches(value))
                {
                    ok = true;
                    break;
                }
            if (!ok)
                throw XsdCompiler.Invalid("cvc-pattern-valid", "value " + XsdLexHelper.Quote(value) + " does not match the required pattern");
        }
    }

    /// <summary>
    /// go-xslt <code>facetSet.checkPatternEnumIn</code>: the pattern and
    /// enumeration facets, with the instance node an enumeration over
    /// xs:QName/xs:NOTATION needs to expand the value.
    /// </summary>
    internal static void CheckPatternEnumIn(XsdFacetSet facets, string value, AtomicType prim, IXdmNode? at)
    {
        CheckPatternIn(facets, value);
        if (facets.hasEnum)
        {
            bool ok = false;
            bool qNameLike = prim == AtomicType.QName || prim == AtomicType.Notation;
            for (int i = 0; i < facets.enumeration.Count; i++)
            {
                if (ValueEqual(value, facets.enumeration[i], prim))
                {
                    ok = true;
                    break;
                }
                // An enumeration over xs:QName/xs:NOTATION constrains the value space,
                // whose members are expanded names: the facet's prefix and the
                // instance's need not be spelled alike, only bound alike. Each side is
                // expanded against its own declaring element.
                if (qNameLike &&
                    at != null &&
                    i < facets.enumQName.Count &&
                    facets.enumQName[i].Length != 0 &&
                    XsdNodes.ResolveQName(at, value).ToString().Equals(facets.enumQName[i]))
                {
                    ok = true;
                    break;
                }
            }
            if (!ok)
                throw EnumerationError(value);
        }
    }

    /// <summary>
    /// go-xslt <code>facetSet.checkListLength</code>: the length, minLength and
    /// maxLength facets of a list type, measured in list items (Datatypes 4.3.1.3
    /// to 4.3.3.3, the list variety case).
    /// </summary>
    internal static void CheckListLength(XsdFacetSet facets, int items)
    {
        if (facets.hasLength && items != facets.length)
            throw XsdCompiler.Invalid("cvc-length-valid", "list length " + items + " != " + facets.length);
        if (facets.hasMinLength && items < facets.minLength)
            throw XsdCompiler.Invalid("cvc-minLength-valid", "list length " + items + " < " + facets.minLength);
        if (facets.hasMaxLength && items > facets.maxLength)
            throw XsdCompiler.Invalid("cvc-maxLength-valid", "list length " + items + " > " + facets.maxLength);
    }
}
