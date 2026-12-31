// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using Xena.XPath.Context;
using Xena.XPath.Ops;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Validation of values against simple types (go-xslt <code>simpletype.go</code>:
/// <code>validate</code>, <code>validateIn</code>, <code>check</code>,
/// <code>checkIn</code>, <code>fixedEqual</code>, <code>atomicEqual</code>,
/// <code>firstMemberRaw</code>, the primitive lexical checks).
/// 
/// Union member lists may be cyclic (XSD 1.0 tolerates a pure-union cycle), so
/// every walk over members and item types keeps the unions it is inside of and
/// a depth counter: re-entering a union that is being checked is a member that
/// does not accept the value, and a nesting beyond .MAX_DEPTH is no
/// verdict. The base chain is walked iteratively.
/// </summary>
sealed class XsdSimpleTypeValidator
{
    /// <summary>The deepest nesting of union members and list item types followed.</summary>
    private const int MaxDepth = 256;
    /// <summary>The longest base chain followed.</summary>
    internal const int MaxChain = 10_000;

    private static readonly XsdSimpleTypeValidator Instance = new XsdSimpleTypeValidator();

    private XsdSimpleTypeValidator()
    {}

    /// <summary>
    /// The range check of the built-in integer types for a value that fits a
    /// <code>long</code>: xs:byte, xs:short, xs:int and the unsigned types up to
    /// xs:unsignedInt by their bounds, xs:unsignedLong and
    /// xs:nonNegativeInteger from 0, xs:positiveInteger from 1,
    /// xs:nonPositiveInteger up to 0 and xs:negativeInteger up to -1. Every other
    /// type (xs:integer, xs:long) accepts any <code>long</code>.
    /// </summary>
    private static bool IntegerInRange(long n, AtomicType prim)
    {
        switch (prim)
        {
            case AtomicType.Byte:
                return n >= -128 && n <= 127;
            case AtomicType.Short:
                return n >= -32768 && n <= 32767;
            case AtomicType.Int:
                return n >= -2147483648L && n <= 2147483647L;
            case AtomicType.UnsignedByte:
                return n >= 0 && n <= 255;
            case AtomicType.UnsignedShort:
                return n >= 0 && n <= 65535;
            case AtomicType.UnsignedInt:
                return n >= 0 && n <= 4294967295L;
            case AtomicType.UnsignedLong:
            case AtomicType.NonNegativeInteger:
                return n >= 0;
            case AtomicType.PositiveInteger:
                return n >= 1;
            case AtomicType.NonPositiveInteger:
                return n <= 0;
            case AtomicType.NegativeInteger:
                return n <= -1;
            default:
                // xs:integer, xs:long: unbounded within long
                return true;
        }
    }


    private static XsdInvalidException NotValid(string value, AtomicType prim)
    {
        return XsdCompiler.Invalid("cvc-datatype-valid", XsdLexHelper.Quote(value) + " is not a valid " + prim.QualifiedName);
    }

    /// <summary>
    /// XSD 1.0 prohibits the year 0000 in the date family; XSD 1.1 reads it as
    /// 1 BCE (proleptic calendar).
    /// </summary>
    private static bool IsYearZero(AtomicType prim, string value)
    {
        switch (prim)
        {
            case AtomicType.Date:
            case AtomicType.DateTime:
            case AtomicType.GYear:
            case AtomicType.GYearMonth:
                return value.StartsWith("0000", StringComparison.Ordinal) || value.StartsWith("-0000", StringComparison.Ordinal);
            default:
                return false;
        }
    }

    private static bool IsStringFamily(AtomicType prim)
    {
        switch (prim)
        {
            case AtomicType.String:
            case AtomicType.NormalizedString:
            case AtomicType.Token:
            case AtomicType.AnyAtomicType:
            case AtomicType.UntypedAtomic:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// go-xslt <code>checkPrimitiveLexical</code> without an exception: whether a
    /// value is in the built-in primitive's lexical space. The string-family
    /// types are handled directly; everything else defers to the cast of
    /// phoxtrot-xpath, with the integer and decimal lexical spaces guarded
    /// explicitly.
    /// </summary>
    private static bool IsPrimitiveLexical(AtomicType prim, string value, XsdVersion version)
    {
        switch (prim)
        {
            case AtomicType.String:
            case AtomicType.NormalizedString:
            case AtomicType.Token:
            case AtomicType.AnyAtomicType:
            case AtomicType.UntypedAtomic:
                // String family: every value is lexically valid (_isStringFamily)
                return true;
            case AtomicType.QName:
            case AtomicType.Notation:
                // Structural lexical check only, no namespace resolution, so an unbound
                // prefix is not an error here
                return XsdLexHelper.ValidQNameLexical(value);
            case AtomicType.Language:
                return XsdLexical.IsLanguage(value);
            case AtomicType.Name:
                return XsdLexical.IsName(value);
            case AtomicType.NCName:
            case AtomicType.Id:
            case AtomicType.IdRef:
            case AtomicType.Entity:
                return XsdLexScan.IsNCNameLex(value);
            case AtomicType.NmToken:
                return XsdLexical.IsNmtoken(value);
            case AtomicType.HexBinary:
                return XsdLexScan.IsHexBinaryLex(value);
            case AtomicType.Base64Binary:
                return XsdLexScan.IsBase64BinaryLex(value);
            case AtomicType.Double:
            case AtomicType.Float:
                // Overflow maps to the infinities and is a valid double/float, so the
                // lexical shape is validated directly rather than through the cast
                // "+INF" entered the float/double lexical space only in XSD 1.1
                return XsdLexical.IsDoubleLexical(value) && !(version == XsdVersion.V10 && "+INF".Equals(value));
            default:
                break;
        }
        // The integer/decimal lexical spaces need an explicit guard
        if (prim.IsIntegerFamily)
        {
            if (!XsdLexScan.IsIntegerLex(value))
                return false;
            // A value that fits a long is range-checked here without building the
            // cast's atomic; one that overflows takes the cast
            try
            {
                var n = long.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                return IntegerInRange(n, prim);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                // Falls through to the cast
            }
        }
        if (prim == AtomicType.Decimal)
            return XsdLexScan.IsDecimalLex(value);
        if (version == XsdVersion.V10 && IsYearZero(prim, value))
            return false;
        // Fast path: the common xs:date and xs:dateTime forms are decided in place,
        // with the verdict of the cast, without building the value
        ETriState date = XsdLexScan.GetDateLexFast(prim, value);
        if (date.IsKnown)
            return date.IsTrue;
        return XsdValueCompare.CastOrNull(value, prim) != null;
    }

    /// <summary>
    /// go-xslt <code>checkPrimitiveLexical</code>: validate against the built-in
    /// primitive's lexical space (._isPrimitiveLexical).
    /// </summary>
    internal static void CheckPrimitiveLexical(AtomicType prim, string value, XsdVersion version)
    {
        if (!IsPrimitiveLexical(prim, value, version))
        {
            if (version == XsdVersion.V10 && IsYearZero(prim, value))
                throw XsdCompiler.Invalid("cvc-datatype-valid", "year 0000 is not a valid year in XSD 1.0");
            throw NotValid(value, prim);
        }
    }

    /// <summary>
    /// Whether a value is certainly refused by a type for a reason found without
    /// an exception: the type is atomic with a base chain of atomic types up to
    /// its built-in primitive (cached as
    /// ()), and the value,
    /// normalised with the type's whiteSpace, is not in the lexical space of that
    /// primitive, which ._checkAtomicRecursive checks before any facet. Union members are asked this before they are validated,
    /// so that the common refusal costs no exception (go-xslt
    /// <code>lexicallyOut</code>).
    /// </summary>
    internal static bool IsLexicallyRefused(XsdSimpleType type, string raw, XsdVersion version)
    {
        XsdSimpleType.ValidationCache? cache = type.validationCache;
        if (cache == null || !cache.PrimitiveLexical)
            return false;
        return !IsPrimitiveLexical(cache.Prim, XsdWhiteSpace.Apply(cache.WhiteSpace, raw), version);
    }

    /// <summary>
    /// Whether .validateIn can reject no value of a type (go-xslt
    /// <code>SimpleType.allValid</code>): an atomic type whose base chain consists
    /// of atomic types only, none of them the absent type or xs:error, none with
    /// a constraining facet other than whiteSpace or an XSD 1.1 assertion, ending
    /// at a built-in whose lexical space is every string. This mirrors the walk
    /// of ._checkAtomicRecursive, including its .MAX_CHAIN bound
    /// (a longer chain is not accepted, as the general path refuses it). The
    /// whiteSpace normalisation then only feeds checks that cannot fail.
    /// </summary>
    internal static bool IsEveryStringAccepted(XsdSimpleType type)
    {
        XsdSimpleType s = type;
        for (int n = 0; n <= MaxChain; n++)
        {
            if (s == XsdSimpleType.Absent ||
                s == XsdSimpleType.Error ||
                s.variety != XsdVariety.Atomic ||
                s.facets.HasConstrainingFacets ||
                s.assertions.Count != 0)
                return false;
            if (s.@base == null)
                return IsStringFamily(s.ResolvePrim());
            s = s.@base;
        }
        return false;
    }

    private static bool IsSamePrimitive(AtomicType primA, AtomicType primB)
    {
        AtomicType a = XsdComponentChecks.XsdPrimitiveOf(primA);
        AtomicType b = XsdComponentChecks.XsdPrimitiveOf(primB);
        // xsdPrimitiveOf keeps yearMonthDuration and dayTimeDuration, whose values
        // are durations
        return a == b || (a.IsDurationFamily && b.IsDurationFamily);
    }

    /// <summary>
    /// Compare two atomic lexicals in the value spaces of their built-in types:
    /// each is cast to its own and they are compared with
    /// XdmAtomic).
    /// </summary>
    private static bool AtomicEqual(AtomicType primA, string aText, AtomicType primB, string bText)
    {
        XdmAtomic? a = XsdValueCompare.CastOrNull(aText, primA);
        XdmAtomic? b = XsdValueCompare.CastOrNull(bText, primB);
        if (a == null || b == null)
            return false;
        return XsdValueCompare.IsEqual(a, b);
    }

    /// <summary>
    /// Whether a value of the type can hold an xs:QName or xs:NOTATION value: an
    /// atomic type of such a primitive, a list of such items or a union with
    /// such a member. Beyond .MAX_DEPTH the answer is <code>true</code>,
    /// which only takes the general path.
    /// </summary>
    private static bool MayHoldQNameRecursive(XsdSimpleType? type, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null)
            return false;
        if (depth > MaxDepth)
            return true;
        switch (type.variety)
        {
            case XsdVariety.Atomic:
            {
                AtomicType prim = type.ResolvePrim();
                return prim == AtomicType.QName || prim == AtomicType.Notation;
            }
            case XsdVariety.List:
                return MayHoldQNameRecursive(type.item, depth + 1);
            case XsdVariety.Union:
                foreach (var member in type.members)
                    if (MayHoldQNameRecursive(member, depth + 1))
                        return true;
                return false;
            default:
                return false;
        }
    }

    private static bool ListEnumMatch(XsdFacetSet facets, List<string> items, XsdSimpleType? item, IXdmNode? at, bool qNames, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (item == null)
            return false;
        for (int @enum = 0; @enum < facets.enumeration.Count; @enum++)
        {
            List<string> enumItems = XsdLexHelper.XmlFields(facets.enumeration[@enum]);
            if (enumItems.Count != items.Count)
                continue;
            IXdmNode? enumScope = qNames && @enum < facets.enumScope.Count ? facets.enumScope[@enum]
                                                                                                                                                                    : null;
            bool equal = true;
            for (int i = 0; i < enumItems.Count; i++)
            {
                string e = enumItems[i];
                string it = items[i];
                // Fast path: equal lexicals are equal values, unless a prefix is read
                // with other namespaces
                if ((qNames || !e.Equals(it)) &&
                    !ValuesEqualRecursive(item, it, at, item, e, enumScope, depth + 1, version))
                {
                    equal = false;
                    break;
                }
            }
            if (equal)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The XSD Part 2 3.2.18 value of an xs:QName (and of an xs:NOTATION) is an
    /// expanded name, so a prefixed lexical is valid only where that prefix is
    /// bound; an unprefixed name is always fine.
    /// </summary>
    private static void CheckQNamePrefixBound(string value, AtomicType prim, IXdmNode at)
    {
        int i = value.IndexOf(':');
        if (i <= 0)
            return;
        string prefix = value[0..i];
        if (XsdNodes.LookupPrefix(at, prefix) == null)
            throw XsdCompiler.Invalid("cvc-datatype-valid", "the prefix " +
                XsdLexHelper.Quote(prefix) +
                " of " +
                prim.QualifiedName +
                " value " +
                XsdLexHelper.Quote(value) +
                " is not bound to a namespace");
    }


    private static XsdUnsupportedException TooDeep()
    {
        return new XsdUnsupportedException("Simple type nesting (union members, list item types) deeper than " +
            MaxDepth +
            " levels, possibly a cyclic union");
    }

    /// <summary>
    /// Check a normalised value against a list type. The value is split at XML
    /// whitespace. For every step of the base chain the length facets apply to
    /// the item count, and pattern and enumeration to the whole lexical; an
    /// enumeration miss is forgiven when the items equal an enumerated list item
    /// by item in the value space of an atomic item type. Then every item is
    /// checked against the item type. Finally, if any step carries assertions,
    /// they are all evaluated with <code>$value</code> bound to the sequence of
    /// typed items.
    /// </summary>
    private static void CheckListRecursive(XsdSimpleType type, string valueText, IXdmNode? at, HashSet<XsdSimpleType> active, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<string> items = XsdLexHelper.XmlFields(valueText);
        // Items that can be QNames are compared as expanded names where the
        // namespaces of the instance are known (Datatypes 1.1 section 3.3.18), not
        // by their lexicals
        bool qNames = at != null && MayHoldQNameRecursive(type.item, depth + 1);
        // Every restriction step's facets apply (a derived list must still honour
        // the base's, e.g. the built-in list types' minLength 1); item checks run
        // once against the resolved item type
        XsdSimpleType? s = type;
        bool hasAsserts = false;
        for (int n = 0; s != null; n++)
        {
            if (n > MaxChain)
                throw TooDeep();
            XsdFacetValidator.CheckListLength(s.facets, items.Count);
            if (qNames && s.facets.hasEnum)
            {
                XsdFacetValidator.CheckPatternIn(s.facets, valueText);
                if (!ListEnumMatch(s.facets, items, type.item, at, true, depth, version))
                    throw XsdFacetValidator.EnumerationError(valueText);
            }
            else
                try
                {
                    XsdFacetValidator.CheckPatternEnumIn(s.facets, valueText, AtomicType.String, at);
                }
                catch (XsdInvalidException ex)
                {
                    // The patterns passed (they are checked first); the enumeration
                    // compares values, so "01 2" is the enumerated "1 2" of an xs:int list
                    if (!"cvc-enumeration-valid".Equals(ex.Error.Code) ||
                        !ListEnumMatch(s.facets, items, type.item, at, false, depth, version))
                        throw;
                }
            if (s.assertions.Count != 0)
                hasAsserts = true;
            s = s.@base;
        }
        if (type.item != null)
            foreach (var item in items)
                CheckInRecursive(type.item, item, at, active, depth + 1, version);
        if (hasAsserts)
        {
            // $value is the sequence of typed items
            XdmSequence typedValue = XsdAssertions.TypedListValue(items, type.item, version);
            int n = 0;
            for (XsdSimpleType? step = type; step != null && n <= MaxChain; step = step.@base, n++)
                XsdAssertions.EvalSimpleAssertions(step.assertions, typedValue);
        }
    }

    /// <summary>
    /// Check a value against a union type. The members are tried in order, each
    /// with its own whiteSpace processing applied to the value; the first one
    /// that accepts it is the accepting member. Then, for the union and every
    /// union in its base chain (a restriction of a union restricts all facets of
    /// its base), the pattern facets must hold for the value as given or, failing
    /// that, for the value as normalised by the accepting member, the value in
    /// the accepting member must equal the value of an enumeration literal (see
    /// ._unionEnumMatch), and the assertions are evaluated with
    /// <code>$value</code> typed by the accepting member.
    /// </summary>
    private static void CheckUnionRecursive(XsdSimpleType type, string value, IXdmNode? at, HashSet<XsdSimpleType> active, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdSimpleType? accepting = null;
        active.Add(type);
        try
        {
            foreach (var member in type.members)
            {
                // Fast path: a member whose primitive refuses the lexical is skipped
                // without the exception of its validation
                if (IsLexicallyRefused(member, value, version))
                    continue;
                // Each member applies its own whiteSpace processing (a union has none
                // of its own), so validate, not check, the value against the member
                try
                {
                    ValidateInRecursive(member, value, at, active, depth + 1, version);
                    accepting = member;
                    break;
                }
                catch (XsdInvalidException)
                {
                    // Next member
                }
            }
        }
        finally
        {
            active.Remove(type);
        }
        if (accepting == null)
            throw XsdCompiler.Invalid("cvc-datatype-valid", "value " + XsdLexHelper.Quote(value) + " is not valid for any union member");
        // Pattern facets on the union restriction constrain the whole lexical in
        // addition to member validity. They also hold if they match the value as
        // normalised by the accepting member's whiteSpace. The enumeration compares
        // values: the value of the accepting member with the value of each
        // enumeration literal in its own first accepting member. Every union step
        // of the base chain contributes its facets and assertions.
        string memberValue = XsdWhiteSpace.Apply(accepting.CachedWhiteSpace, value);
        XsdSimpleType? step = type;
        for (int n = 0; step != null && step.variety == XsdVariety.Union; n++)
        {
            if (n > MaxChain)
                throw TooDeep();
            try
            {
                XsdFacetValidator.CheckPatternIn(step.facets, value);
            }
            catch (XsdInvalidException ex)
            {
                if (memberValue.Equals(value))
                    throw;
                try
                {
                    XsdFacetValidator.CheckPatternIn(step.facets, memberValue);
                }
                catch (XsdInvalidException)
                {
                    throw ex;
                }
            }
            if (step.facets.hasEnum && !UnionEnumMatch(step, value, at, accepting, depth, version))
                throw XsdFacetValidator.EnumerationError(value);
            if (step.assertions.Count != 0)
            {
                // $value carries the accepting member's type, the items of a list
                // member
                XsdAssertions.EvalSimpleAssertions(step.assertions, accepting.variety == XsdVariety.Atomic ? XsdAssertions.TypedAtomicValue(memberValue, accepting.CachedPrim)
                                                                                                                                                                                : XsdAssertions.TypedValueOf(accepting, value, version));
            }
            step = step.@base;
        }
    }

    /// <summary>
    /// Check a normalised value against an atomic type and its base chain. The
    /// chain is collected up to the first base that is not a plain atomic type
    /// (a list, a union, the absent type or xs:error); such a base is checked
    /// first as a whole. Then, from the deepest base to the type itself, each
    /// step applies its facets and its assertions (with <code>$value</code> typed
    /// by the step's primitive). The lexical space of the built-in primitive -
    /// and, for xs:QName and xs:NOTATION with a node available, that the prefix
    /// is bound - is checked at the deepest step only when the chain ends at a
    /// built-in.
    /// </summary>
    private static void CheckAtomicRecursive(XsdSimpleType type, string value, IXdmNode? at, HashSet<XsdSimpleType> active, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // The base chain, walked iteratively: the deepest base is checked first
        List<XsdSimpleType> chain = new();
        XsdSimpleType? @delegate = null;
        XsdSimpleType s = type;
        while (true)
        {
            if (chain.Count > MaxChain)
                throw TooDeep();
            chain.Add(s);
            XsdSimpleType? @base = s.@base;
            if (@base == null)
                break;
            if (@base == XsdSimpleType.Absent || @base == XsdSimpleType.Error || @base.variety != XsdVariety.Atomic)
            {
                @delegate = @base;
                break;
            }
            s = @base;
        }
        if (@delegate != null)
            CheckInRecursive(@delegate, value, at, active, depth + 1, version);
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            XsdSimpleType level = chain[i];
            AtomicType prim = level.CachedPrim;
            if (i == chain.Count - 1 && @delegate == null)
            {
                CheckPrimitiveLexical(prim, value, version);
                // Skipped when no node is available (a value checked outside any
                // instance, e.g. a schema's own default): only the shape is checked
                if (at != null && (prim == AtomicType.QName || prim == AtomicType.Notation))
                    CheckQNamePrefixBound(value, prim, at);
            }
            XsdSimpleType.ValidationCache? levelCache = level.validationCache;
            XsdFacetValidator.CheckIn(level.facets, levelCache != null ? levelCache.Bounds : null, value, prim, at);
            if (level.assertions.Count != 0)
                XsdAssertions.EvalSimpleAssertions(level.assertions, XsdAssertions.TypedAtomicValue(value, prim));
        }
    }

    /// <summary>
    /// Check an already normalised value against a simple type, dispatching on
    /// its variety. The absent type (a type reference that never resolved) and
    /// xs:error refuse every value with cvc-type. A union that is already being
    /// checked on the current path refuses the value, which bounds a cyclic
    /// member list.
    /// </summary>
    private static void CheckInRecursive(XsdSimpleType type, string value, IXdmNode? at, HashSet<XsdSimpleType> active, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxDepth)
            throw TooDeep();
        if (type == XsdSimpleType.Absent)
        {
            // Using a declaration whose type reference never resolved is the error
            // the Missing family defers to validation time
            throw XsdCompiler.Invalid("cvc-type", "the declaration's type " + type.name.Local[1..] + " is absent from the schema");
        }
        if (type == XsdSimpleType.Error)
            throw XsdCompiler.Invalid("cvc-type", "xs:error has an empty value space");
        switch (type.variety)
        {
            case XsdVariety.List:
                CheckListRecursive(type, value, at, active, depth, version);
                break;
            case XsdVariety.Union:
                // A union that is being checked already is a member that accepts no
                // value, which is what bounds a cyclic member list
                if (active.Contains(type))
                    throw XsdCompiler.Invalid("cvc-datatype-valid", "value " + XsdLexHelper.Quote(value) + " reaches a cyclic union");
                CheckUnionRecursive(type, value, at, active, depth, version);
                break;
            default:
                CheckAtomicRecursive(type, value, at, active, depth, version);
                break;
        }
    }

    /// <summary>
    /// Apply the type's effective whiteSpace facet to a raw value and check the
    /// result with ._checkInRecursive.
    /// </summary>
    private static void ValidateInRecursive(XsdSimpleType type, string raw, IXdmNode? at, HashSet<XsdSimpleType> active, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        CheckInRecursive(type, XsdWhiteSpace.Apply(type.CachedWhiteSpace, raw), at, active, depth, version);
    }

    /// <summary>
    /// The first member of a union that accepts a raw value with its own
    /// whiteSpace processing, checked without a namespace context (so a prefixed
    /// QName is only checked for its shape). The union itself counts as active,
    /// so a cyclic member refuses the value.
    /// </summary>
    private static XsdSimpleType? FirstMember(XsdSimpleType type, string raw, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        HashSet<XsdSimpleType> active = new();
        active.Add(type);
        foreach (var member in type.members)
        {
            // Fast path: skip a member whose primitive refuses the lexical, without
            // an exception
            if (IsLexicallyRefused(member, raw, version))
                continue;
            try
            {
                ValidateInRecursive(member, raw, null, active, 1, version);
                return member;
            }
            catch (XsdInvalidException)
            {
                // Next member
            }
        }
        return null;
    }

    /// <summary>
    /// Value equality of two raw lexicals, each in the value space of its own
    /// simple type (Datatypes 1.1 2.2.2, as the enumeration facet and value
    /// constraints use it). A union side takes the value of its first member
    /// that accepts the lexical (with that member's whiteSpace processing), so a
    /// union of xs:int and xs:boolean reads <code>1</code> as an integer. Two
    /// lists are equal if they have the same number of items and the items are
    /// pairwise equal in the item types (lexically without an item type); a list
    /// of one item equals an atomic value equal to that item. Two atomic values
    /// are equal if their built-in types share a primitive and the lexicals,
    /// normalised with each type's whiteSpace, are equal strings or cast to equal
    /// values (XdmAtomic)).
    /// </summary>
    private static bool ValuesEqualRecursive(XsdSimpleType typeA, string a, IXdmNode? atA, XsdSimpleType typeB, string b, IXdmNode? atB, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxDepth)
            throw TooDeep();
        if (typeA.variety == XsdVariety.Union)
        {
            XsdSimpleType? member = FirstMember(typeA, a, version);
            return member != null && ValuesEqualRecursive(member, a, atA, typeB, b, atB, depth + 1, version);
        }
        if (typeB.variety == XsdVariety.Union)
        {
            XsdSimpleType? member = FirstMember(typeB, b, version);
            return member != null && ValuesEqualRecursive(typeA, a, atA, member, b, atB, depth + 1, version);
        }
        bool listA = typeA.variety == XsdVariety.List;
        bool listB = typeB.variety == XsdVariety.List;
        if (listA && listB)
        {
            List<string> fa = XsdLexHelper.XmlFields(a);
            List<string> fb = XsdLexHelper.XmlFields(b);
            if (fa.Count != fb.Count)
                return false;
            for (int i = 0; i < fa.Count; i++)
            {
                // Without an item type on both sides the items stay strings
                if (typeA.item == null || typeB.item == null)
                {
                    if (!fa[i].Equals(fb[i]))
                        return false;
                    continue;
                }
                if (!ValuesEqualRecursive(typeA.item, fa[i], atA, typeB.item, fb[i], atB, depth + 1, version))
                    return false;
            }
            return true;
        }
        if (listA || listB)
        {
            // A list of length one equals an atomic value equal to its item
            XsdSimpleType list = listA ? typeA : typeB;
            List<string> items = XsdLexHelper.XmlFields(listA ? a : b);
            if (items.Count != 1 || list.item == null)
                return false;
            return listA ? ValuesEqualRecursive(list.item, items[0], atA, typeB, b, atB, depth + 1, version)
                                        : ValuesEqualRecursive(typeA, a, atA, list.item, items[0], atB, depth + 1, version);
        }
        AtomicType primA = typeA.ResolvePrim();
        AtomicType primB = typeB.ResolvePrim();
        if (!IsSamePrimitive(primA, primB))
            return false;
        string na = XsdWhiteSpace.Apply(typeA.EffectiveWhiteSpace(), a);
        string nb = XsdWhiteSpace.Apply(typeB.EffectiveWhiteSpace(), b);
        // The value of an xs:QName or xs:NOTATION is an expanded name (Datatypes
        // 1.1 section 3.3.18): with the namespaces of both sides at hand, the
        // prefixes are resolved, and equal lexicals need not be equal values
        if (atA != null && atB != null && (primA == AtomicType.QName || primA == AtomicType.Notation))
            return XsdNodes.ResolveQName(atA, na).Equals(XsdNodes.ResolveQName(atB, nb));
        // Fast path: equal normalised lexicals of one primitive are one value
        if (na.Equals(nb))
            return true;
        return AtomicEqual(primA, na, primB, nb);
    }

    /// <summary>
    /// The enumeration facet of one union step (Datatypes 1.1 4.3.5, 4.1.2.3):
    /// the value, read in the member that accepted it, must equal the value of
    /// an enumeration literal, read in the first member of the step that accepts
    /// the literal. Values of different primitives are never equal, so with
    /// <code>memberTypes="xs:int xs:boolean"</code> the literal <code>1</code>
    /// admits <code>01</code> but not <code>true</code>.
    /// </summary>
    private static bool UnionEnumMatch(XsdSimpleType step, string value, IXdmNode? at, XsdSimpleType accepting, int depth, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdFacetSet facets = step.facets;
        bool qNames = at != null && MayHoldQNameRecursive(step, depth + 1);
        // Fast path: a literal spelled like the value has the same first member
        // and the same value, without validating the literals against the members
        // - unless a QName prefix in it is read with other namespaces
        if (!qNames)
            foreach (var enumText in facets.enumeration)
                if (enumText.Equals(value))
                    return true;
        for (int enumCount = 0; enumCount < facets.enumeration.Count; enumCount++)
        {
            string enumText = facets.enumeration[enumCount];
            IXdmNode? enumScope = qNames && enumCount < facets.enumScope.Count ? facets.enumScope[enumCount]
                                                                                                                                                                    : null;
            XsdSimpleType? enumMember = FirstMember(step, enumText, version);
            if (enumMember != null &&
                ValuesEqualRecursive(accepting, value, at, enumMember, enumText, enumScope, depth + 1, version))
                return true;
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>SimpleType.validate</code>: apply the type's whiteSpace and
    /// check the value (lexical space, facets, list items, union members). A value
    /// of a QName/NOTATION-based type is checked without namespace context.
    /// </summary>
    internal static void Validate(XsdSimpleType type, string raw, XsdVersion version)
    {
        ValidateIn(type, raw, null, version);
    }

    /// <summary>
    /// go-xslt <code>SimpleType.validateIn</code>: .validate with the
    /// namespace context of an instance node (for QName/NOTATION prefixes).
    /// </summary>
    internal static void ValidateIn(XsdSimpleType type, string raw, IXdmNode? at, XsdVersion version)
    {
        XsdSimpleType.ValidationCache? cache = type.validationCache;
        // Fast path: a chain of plain string types without facets or assertions
        // rejects no value, so neither the whiteSpace normalisation nor the walk
        // up the chain is needed (isEveryStringAccepted)
        if (cache != null && cache.AcceptsEveryString)
            return;
        ValidateInRecursive(type, raw, at, new(), 0, version);
    }

    /// <summary>
    /// go-xslt <code>SimpleType.check</code>: check an already whitespace
    /// normalised value.
    /// </summary>
    internal static void Check(XsdSimpleType type, string value, XsdVersion version)
    {
        CheckInRecursive(type, value, null, new(), 0, version);
    }

    /// <summary>
    /// go-xslt <code>SimpleType.checkIn</code>: .check with the instance
    /// node of a QName/NOTATION value.
    /// </summary>
    internal static void CheckIn(XsdSimpleType type, string value, IXdmNode? at, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        CheckInRecursive(type, value, at, new(), 0, version);
    }

    /// <summary>
    /// go-xslt <code>SimpleType.fixedEqual</code>: whether instance content equals
    /// a fixed value constraint in the type's value space. Both lexicals are
    /// normalised with the governing type's whiteSpace (for a union, the
    /// whiteSpace of the first member accepting each side), then compared as
    /// values with ._valuesEqualRecursive: for a union the two sides may
    /// land in different members and are equal if their values are.
    /// </summary>
    internal static bool FixedEqual(XsdSimpleType type, string content, IXdmNode? contentAt, string @fixed, IXdmNode? fixedScope, XsdVersion version)
    {
        return ValuesEqualRecursive(type, content, contentAt, type, @fixed, fixedScope, 0, version);
    }

    /// <summary>
    /// go-xslt <code>sameFixed</code>: whether two fixed value constraints are the
    /// same value of the type (Structures 1.1 section 3.2.6.3 au-props-correct.2,
    /// 3.4.6.3 derivation-ok-restriction, src-redefine.7.2.2), each read with the
    /// namespaces of its own element: <code>1</code> and <code>01</code> are one
    /// xs:int, <code>a</code> and <code> a</code> are two xs:string values.
    /// Without a type the collapsed texts are compared.
    /// </summary>
    internal static bool SameFixed(XsdSimpleType? type, string a, IXdmNode? scopeA, string b, IXdmNode? scopeB, XsdVersion version)
    {
        if (type == null)
            return XsdLexHelper.LexEqualCollapsed(a, b);
        return FixedEqual(type, a, scopeA, b, scopeB, version);
    }

    /// <summary>
    /// go-xslt <code>SimpleType.firstMemberRaw</code>: the first union member whose
    /// whiteSpace-normalised reading of the raw value validates (XSD 1.1
    /// assertions and CTA need it).
    /// </summary>
    internal static XsdSimpleType? FirstMemberRaw(XsdSimpleType type, string raw, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return FirstMember(type, raw, version);
    }
}
