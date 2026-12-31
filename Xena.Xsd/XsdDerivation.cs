// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// Type derivation relations of the component model (go-xslt
/// <code>instance.go</code>: <code>parseBlockSet</code>,
/// <code>derivationMethodsTo</code>, <code>typeIdentityEqual</code>,
/// <code>derivesFrom</code>, <code>simpleDerivesFrom</code>). Every walk is
/// bounded.
/// </summary>
sealed class XsdDerivation
{
    internal const string Extension = "extension";
    internal const string Restriction = "restriction";
    internal const string Substitution = "substitution";
    internal const string List = "list";
    internal const string Union = "union";

    private const int MaxChain = 64;
    private const int MaxUnionDepth = 64;

    private static readonly XsdDerivation Instance = new XsdDerivation();

    private XsdDerivation()
    {}

    /// <summary>
    /// Worker of .simpleDerivesFromMode, after cos-st-derived-ok (XSD 1.1
    /// Part 1 section 3.16.6.3) without the blocking keywords:
    /// <ol>
    /// <li>the type or a type on its base chain (at most .MAX_CHAIN
    /// steps) is the base, by identity or by equal non-empty name;</li>
    /// <li>else, if the base is a union without facets (of its own or of a
    /// union it restricts), the type derives from one of its member types,
    /// followed recursively through
    /// nested facet-less unions (clause 2.2.4) - only when
    /// <code>bUnionSubst</code> is set, otherwise the answer is
    /// <code>false</code>;</li>
    /// <li>else, if the base is an unnamed built-in reference, the atomic
    /// hierarchy decides: xs:anyAtomicType admits every type, any other built-in
    /// primitive only an atomic type whose primitive derives from it.</li>
    /// </ol>
    /// </summary>
    private static bool SimpleDerivesFromModeImpl(XsdSimpleType type, XsdSimpleType @base, bool unionSubst, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxUnionDepth)
            return false;
        XsdSimpleType? s = type;
        for (int n = 0; s != null && n < MaxChain; n++)
        {
            if (s == @base || (!s.name.IsZero && s.name.Equals(@base.name)))
                return true;
            s = s.@base;
        }
        // A member of a union is substitutable for the union while the union
        // carries no facets, of its own or of a union it restricts
        // (cos-st-derived-ok 2.2.4.3)
        if (@base.variety == XsdVariety.Union && !@base.HasUnionFacets)
        {
            if (!unionSubst)
                return false;
            foreach (var member in @base.members)
                if (SimpleDerivesFromModeImpl(type, member, true, depth + 1))
                    return true;
            return false;
        }
        // The atomic-hierarchy fallback applies only to a reference to a built-in
        // type, not to a type declared with facets on a built-in base (no member
        // of a union that restricts xs:decimal takes xs:int)
        if (@base.IsBuiltinReference)
        {
            AtomicType basePrim = @base.ResolvePrim();
            if (basePrim == AtomicType.AnyAtomicType)
                return true;
            return type.variety == XsdVariety.Atomic && AtomDerivesFrom(type.ResolvePrim(), basePrim);
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>xpath.AtomDerivesFrom</code>: xs:anyAtomicType admits
    /// everything, xs:numeric its members, xs:error nothing.
    /// </summary>
    internal static bool AtomDerivesFrom(AtomicType? type, AtomicType? @base)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (@base == AtomicType.AnyAtomicType)
            return true;
        if (type == null || @base == null)
            return false;
        if (@base == AtomicType.Numeric)
            return type.Value.IsNumeric;
        if (@base == AtomicType.Error)
            return false;
        return type.Value.IsDerivedFrom(@base.Value);
    }

    /// <summary>
    /// Parse a block/final value into the set of derivation methods.
    /// <code>#all</code> stands for restriction, extension and substitution.
    /// </summary>
    internal static HashSet<string> ParseBlockSet(string value)
    {
        HashSet<string> ret = new();
        foreach (var token in XsdWhiteSpace.CollapseText(value).Split(" "))
        {
            if (token.Length == 0)
                continue;
            if ("#all".Equals(token))
            {
                ret.Add(Restriction);
                ret.Add(Extension);
                ret.Add(Substitution);
            }
            else
                ret.Add(token);
        }
        return ret;
    }

    internal static bool TypeIdentityEqual(IXsdType? a, IXsdType? b)
    {
        if (a == b)
            return true;
        if (a is XsdComplexType ca)
        {
            if (b is XsdComplexType cb)
                return !ca.name.IsZero && ca.name.Equals(cb.name);
            return false;
        }
        if (a is XsdSimpleType sa && b is XsdSimpleType sb)
        {
            if (!sa.name.IsZero && sa.name.Equals(sb.name))
                return true;
            // Two direct references to the same built-in denote the same type, also
            // xs:dateTimeStamp, which has a facet of its own
            return sa.IsBuiltinReference && sb.IsBuiltinReference && sa.prim == sb.prim;
        }
        return false;
    }

    /// <summary>go-xslt <code>simpleDerivesFromMode</code>.</summary>
    internal static bool SimpleDerivesFromMode(XsdSimpleType type, XsdSimpleType @base, bool unionSubst)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return SimpleDerivesFromModeImpl(type, @base, unionSubst, 0);
    }

    /// <summary>
    /// go-xslt <code>simpleDerivesFrom</code>: .simpleDerivesFromMode
    /// with a union's member types counting as derived from the union.
    /// </summary>
    internal static bool SimpleDerivesFrom(XsdSimpleType type, XsdSimpleType @base)
    {
        return SimpleDerivesFromMode(type, @base, true);
    }

    /// <summary>go-xslt <code>derivesFromMode</code>.</summary>
    internal static bool DerivesFromMode(IXsdType? type, IXsdType? @base, bool unionSubst)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (@base == null)
            return true;
        if (@base is XsdComplexType cBase && cBase.IsAnyType)
            return true;
        if (@base is XsdSimpleType sBase)
        {
            // Every type derives from xs:anySimpleType, a fresh unnamed wrapper on
            // each reference ...
            if (sBase.name.IsZero &&
                sBase.baseBuiltin &&
                sBase.@base == null &&
                !sBase.facets.Any() &&
                sBase.variety == XsdVariety.Atomic &&
                sBase.prim == AtomicType.AnyAtomicType)
            {
                // ... but no complex type without simple content (xs:anyType sits
                // above it)
                return !(type is XsdComplexType cType) || cType.kind == XsdContentKind.Simple;
            }
            if (type is XsdSimpleType sType)
                return SimpleDerivesFromMode(sType, sBase, unionSubst);
        }
        IXsdType? cur = type;
        for (int i = 0; cur != null && i < MaxChain; i++)
        {
            if (TypeIdentityEqual(cur, @base))
                return true;
            if (cur is XsdComplexType ct)
            {
                cur = ct.baseType;
                // Type Derivation OK (Complex) 2.3.2: from a simple type on, the
                // relation is the one of simple types
                if (cur is XsdSimpleType cs &&
                    @base is XsdSimpleType bs &&
                        SimpleDerivesFromMode(cs, bs, unionSubst))
                    return true;
            }
            else
                if (cur is XsdSimpleType st)
                    cur = st.@base;
                else
                    cur = null;
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>derivesFrom</code>: type is base, or derives from it through
    /// extension/restriction (union members substitutable).
    /// </summary>
    internal static bool DerivesFrom(IXsdType? type, IXsdType? @base)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return DerivesFromMode(type, @base, true);
    }

    /// <summary>go-xslt <code>derivationMethodsTo</code>.</summary>
    internal static HashSet<string> DerivationMethodsTo(IXsdType? type, IXsdType? @base)
    {
        bool anyTypeBase = @base is XsdComplexType cb && cb.IsAnyType;
        HashSet<string> methods = new();
        IXsdType? cur = type;
        for (int i = 0; cur != null && i < MaxChain; i++)
        {
            if (TypeIdentityEqual(cur, @base))
                return methods;
            if (cur is XsdComplexType c)
            {
                if (c.derivation.Length != 0)
                {
                    methods.Add(c.derivation);
                    cur = c.baseType;
                }
                else
                    if (!c.IsAnyType)
                    {
                        // A complexType with no explicit derivation is an implicit
                        // restriction of xs:anyType
                        methods.Add(Restriction);
                        if (anyTypeBase)
                            return methods;
                        cur = null;
                    }
                    else
                        cur = c.baseType;
            }
            else
                if (cur is XsdSimpleType s)
                {
                    methods.Add(Restriction);
                    if (s.@base != null)
                        cur = s.@base;
                    else
                    {
                        // The user chain bottomed out on a built-in base
                        if (@base is XsdSimpleType bs2 &&
                            bs2.@base == null &&
                            bs2.baseBuiltin &&
                            bs2.name.IsZero &&
                            s.baseBuiltin &&
                            AtomDerivesFrom(s.prim, bs2.prim))
                            return methods;
                        // A simple-type root's ultimate base is xs:anySimpleType -> xs:anyType
                        if (anyTypeBase)
                            return methods;
                        cur = null;
                    }
                }
                else
                    cur = null;
        }
        // Union-member substitutability counts as derivation by restriction
        if (@base is XsdSimpleType bs && bs.variety == XsdVariety.Union)
            if (type is XsdSimpleType ts && SimpleDerivesFrom(ts, bs))
            {
                HashSet<string> ret = new();
                ret.Add(Restriction);
                return ret;
            }
        return new();
    }
}
