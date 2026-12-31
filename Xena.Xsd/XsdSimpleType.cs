// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// A compiled simple type (atomic, list or union) - go-xslt
/// <code>SimpleType</code>. Fields are filled by the compiler and must not be
/// changed once XsdSchema is built.
/// </summary>
sealed class XsdSimpleType : IXsdType
{
    /// <summary>
    /// What the validation of a value needs of a type, computed once at the end
    /// of compilation (go-xslt <code>cacheSimpleTypes</code>), so that a value
    /// does not walk the base chain for it.
    /// </summary>
    internal sealed record ValidationCache(AtomicType Prim, string WhiteSpace, bool AcceptsEveryString, bool IdLike, bool PrimitiveLexical, XsdFacetValidator. BoundValues? Bounds)
    {}

    /// <summary>
    /// The sentinel bound where an element/attribute <code>@type</code> or a list
    /// <code>@itemType</code> names a component the schema set does not contain:
    /// XSD 1.0's missing-sub-components rules keep such a schema usable, and the
    /// error surfaces only when a declaration carrying the absent type is
    /// exercised at validation time.
    /// </summary>
    internal static readonly XsdSimpleType Absent = new XsdSimpleType(new XsdName("", "\u0000absent"));

    /// <summary>XSD 1.1's xs:error: the type with an empty value space.</summary>
    internal static readonly XsdSimpleType Error = new XsdSimpleType(new XsdName(XsdConstants.NsXs, "error"));

    /// <summary>The empty name for anonymous types.</summary>
    internal XsdName name = XsdName.None;

    internal XsdVariety variety = XsdVariety.Atomic;

    /// <summary>The resolved built-in primitive at the bottom of the base chain, <code>null</code> if unset.</summary>
    internal AtomicType prim;
    /// <summary>The immediate base simple type, <code>null</code> when the base is a built-in.</summary>
    internal XsdSimpleType @base;
    /// <summary><code>true</code> when the base is a built-in (.m_ePrim is authoritative).</summary>
    internal bool baseBuiltin;
    internal XsdFacetSet facets = new XsdFacetSet();
    internal List<XsdDocumentation> docs = new();

    /// <summary>The item type of a list.</summary>
    internal XsdSimpleType item;
    /// <summary>The member types of a union.</summary>
    internal List<XsdSimpleType> members = new();

    /// <summary>
    /// Marks a user-defined type (global or inline) as opposed to the sentinel a
    /// bare built-in reference materialises.
    /// </summary>
    internal bool declared;

    /// <summary>The derivation methods this type forbids (restriction/list/union/extension).</summary>
    internal HashSet<string> final = new();

    /// <summary>XSD 1.1 xs:assertion facets declared at this restriction step.</summary>
    internal List<XsdAssertion> assertions = new();

    /// <summary>
    /// Set at the end of compilation (()) and
    /// never changed afterwards; <code>null</code> for a type created later (a
    /// built-in named by <code>xsi:type</code>) and for the .ABSENT and
    /// .ERROR sentinels, which take the general path.
    /// </summary>
    internal ValidationCache validationCache;

    internal XsdSimpleType()
    {}

    internal XsdSimpleType(XsdName name)
    {
        this.name = name;
    }


    internal static XsdSimpleType Builtin(AtomicType prim)
    {
        XsdSimpleType ret = new XsdSimpleType();
        ret.baseBuiltin = true;
        ret.prim = prim;
        return ret;
    }


    internal static XsdSimpleType AnySimpleType()
    {
        return Builtin(AtomicType.AnyAtomicType);
    }

    /// <summary>Copy every field of another type into this one (Go <code>*st = *o</code>).</summary>
    internal void AssignFrom(XsdSimpleType other)
    {
        this.name = other.name;
        this.variety = other.variety;
        this.prim = other.prim;
        this.@base = other.@base;
        this.baseBuiltin = other.baseBuiltin;
        this.facets = other.facets.Clone;
        this.docs = other.docs;
        this.item = other.item;
        this.members = other.members;
        this.declared = other.declared;
        this.final = other.final;
        this.assertions = other.assertions;
    }


    internal XsdSimpleType ShallowCopy
    {
        get
        {
            XsdSimpleType ret = new XsdSimpleType();
            ret.AssignFrom(this);
            return ret;
        }
    }

    /// <summary>
    /// Reset to a fresh type with the given name (Go
    /// <code>*st = SimpleType{name: k}</code>).
    /// </summary>
    internal void Reset(XsdName name)
    {
        AssignFrom(new XsdSimpleType(name));
    }

    internal bool IsAnonymous => this.name.IsZero;

    /// <summary>go-xslt <code>builtinRef</code>.</summary>
    internal bool IsBuiltinReference => this.baseBuiltin && this.@base == null && this.name.IsZero && !this.declared;

    /// <summary>
    /// go-xslt <code>unionFacets</code>: whether this union has facets (an
    /// assertion is a facet in XSD 1.1) of its own or of a union it restricts,
    /// that is a non-empty {facets} property (Type Derivation OK (Simple)
    /// 2.2.4.3). The base chain is followed while it consists of unions, at most
    /// 64 steps.
    /// </summary>
    internal bool HasUnionFacets
    {
        get
        {
            XsdSimpleType s = this;
            for (int n = 0; s != null && s.variety == XsdVariety.Union && n < 64; n++)
            {
                if (s.facets.Any() || s.assertions.IsNotEmpty)
                    return true;
                s = s.@base;
            }
            return false;
        }
    }

    /// <summary>Walk the base chain to the built-in primitive (cycle-guarded).</summary>
    internal AtomicType ResolvePrim()
    {
        XsdSimpleType s = this;
        for (int n = 0; s != null && n < 64; n++)
        {
            if (s.baseBuiltin)
                return s.prim != null ? s.prim : AtomicType.AnyAtomicType;
            if (s.@base == null)
                return s.prim != null ? s.prim : AtomicType.AnyAtomicType;
            s = s.@base;
        }
        return AtomicType.AnyAtomicType;
    }


    internal string EffectiveWhiteSpace()
    {
        string best = XsdWhiteSpace.PrimitiveWhiteSpace(ResolvePrim(), this.variety);
        XsdSimpleType s = this;
        for (int n = 0; s != null && n < 64; n++)
        {
            if (!s.facets.whiteSpace.IsEmpty)
                best = XsdWhiteSpace.Stronger(best, s.facets.whiteSpace);
            if (s.baseBuiltin || s.@base == null)
                break;
            s = s.@base;
        }
        return best;
    }

    private bool IsAtomicUpToPrimitive()
    {
        if (this == Absent || this == Error || this.variety != XsdVariety.Atomic)
            return false;
        XsdSimpleType s = this;
        for (int n = 0; n <= XsdSimpleTypeValidator.MaxChain; n++)
        {
            XsdSimpleType @base = s.@base;
            if (@base == null)
                return true;
            if (@base == Absent || @base == Error || @base.variety != XsdVariety.Atomic)
                return false;
            s = @base;
        }
        return false;
    }

    /// <summary>
    /// Compute .m_aValidationCache from the compiled type. Called only by
    /// the compiler, at the end of compilation, when the type and its base chain
    /// no longer change.
    /// </summary>
    internal void CreateValidationCache()
    {
        AtomicType prim = ResolvePrim();
        bool iDLike = this.variety != XsdVariety.Atomic ||
            prim == AtomicType.Id ||
            prim == AtomicType.IdRef ||
            prim == AtomicType.Entity;
        this.validationCache = new ValidationCache(prim, EffectiveWhiteSpace(), XsdSimpleTypeValidator.IsEveryStringAccepted(this), iDLike, IsAtomicUpToPrimitive(), this.variety == XsdVariety.Atomic ? XsdFacetValidator.BoundValues.Of(this.facets, prim)
                                                                                                                                                              : null);
    }


    internal AtomicType CachedPrim
    {
        get
        {
            ValidationCache cache = this.validationCache;
            // Fast path: the primitive was resolved at the end of compilation
            return cache != null ? cache.Prim : ResolvePrim();
        }
    }


    internal string CachedWhiteSpace
    {
        get
        {
            ValidationCache cache = this.validationCache;
            // Fast path: the whiteSpace was computed at the end of compilation
            return cache != null ? cache.WhiteSpace : EffectiveWhiteSpace();
        }
    }

    internal bool IsURType
    {
        get
        {
            return this.baseBuiltin &&
                this.@base == null &&
                this.name.IsZero &&
                this.variety == XsdVariety.Atomic &&
                !this.facets.Any() &&
                (this.prim == AtomicType.AnyAtomicType || this.prim == AtomicType.UntypedAtomic);
        }
    }

    internal static bool IsURTypeOf(XsdSimpleType? type)
    {
        return type != null && type.IsURType;
    }

    public override string ToString()
    {
        return "XsdSimpleType[" + (this.name.IsZero ? "anonymous" : this.name.ToString()) + "]";
    }
}
