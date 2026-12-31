// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// A simple type definition of the read-only component model (go-xslt
/// <code>SimpleTypeView</code>).
/// </summary>
public sealed class XsdSimpleTypeView : IXsdTypeDefinitionView
{
    private const int MaxChain = 64;
    private static readonly XsdName AnySimpleType = new XsdName(XsdConstants.NsXs, "anySimpleType");

    private readonly XsdSchemaView view;
    private readonly XsdSimpleType type;

    internal XsdSimpleTypeView(XsdSchemaView view, XsdSimpleType type)
    {
        this.view = view;
        this.type = type;
    }

    public bool IsSimple => true;

    /// <summary>Get the documentation of the type.</summary>
    public List<XsdDocumentation> Documentation => this.type.docs.Clone();

    /// <summary>Get the constraining facets in force.</summary>
    public XsdFacetsView Facets
    {
        get
        {
            int? length = null;
            int? minLength = null;
            int? maxLength = null;
            string? minIncl = null;
            string? maxIncl = null;
            string? minExcl = null;
            string? maxExcl = null;
            int? totalDigits = null;
            int? fractionDigits = null;
            string explicitTZ = "";
            List<List<string>> patterns = new();
            XsdSimpleType? s = this.type;
            for (int n = 0; s != null && n < MaxChain; n++)
            {
                XsdFacetSet f = s.facets;
                if (length == null && f.hasLength)
                    length = (f.length);
                if (minLength == null && f.hasMinLength)
                    minLength = (f.minLength);
                if (maxLength == null && f.hasMaxLength)
                    maxLength = (f.maxLength);
                if (minIncl == null && f.hasMinIncl)
                    minIncl = f.minIncl;
                if (maxIncl == null && f.hasMaxIncl)
                    maxIncl = f.maxIncl;
                if (minExcl == null && f.hasMinExcl)
                    minExcl = f.minExcl;
                if (maxExcl == null && f.hasMaxExcl)
                    maxExcl = f.maxExcl;
                if (totalDigits == null && f.hasTotalDigits)
                    totalDigits = (f.totalDigits);
                if (fractionDigits == null && f.hasFractionDigits)
                    fractionDigits = (f.fractionDigits);
                if (explicitTZ.Length == 0)
                    explicitTZ = f.explicitTZ;
                // Every step's patterns must hold; base-most step last
                foreach (var group in f.patternSrc)
                    patterns.Add(group.Clone());
                s = s.@base;
            }
            return new XsdFacetsView(length, minLength, maxLength, minIncl, maxIncl, minExcl, maxExcl, totalDigits, fractionDigits, this.type.EffectiveWhiteSpace(), patterns, explicitTZ);
        }
    }

    /// <summary>
    /// Check a value against this type: the whiteSpace facet is applied, then the
    /// lexical space and all facets (patterns, enumerations, bounds, lengths,
    /// digits, list items, union members) are checked, exactly as the validator
    /// checks an element or attribute value. A value of a QName- or
    /// NOTATION-based type is checked without namespace context.
    /// </summary>
    public XsdError? GetValueError(string value)
    {
        try
        {
            XsdSimpleTypeValidator.Validate(this.type, value, this.view.Schema.Version);
            return null;
        }
        catch (XsdInvalidException ex)
        {
            return ex.Error;
        }
    }

    /// <summary>Check whether a value is valid against this type.</summary>
    public bool IsValidValue(string value)
    {
        return GetValueError(value) == null;
    }


    private static string[]? GetBuiltinBounds(AtomicType prim)
    {
        return (prim) switch
        {
            AtomicType.Long => new string[] { "-9223372036854775808", "9223372036854775807" },
                AtomicType.Int => new string[] { "-2147483648", "2147483647" },
                AtomicType.Short => new string[] { "-32768", "32767" },
                AtomicType.Byte => new string[] { "-128", "127" },
                AtomicType.NonNegativeInteger => new string[] { "0", null! },
                AtomicType.UnsignedLong => new string[] { "0", "18446744073709551615" },
                AtomicType.UnsignedInt => new string[] { "0", "4294967295" },
                AtomicType.UnsignedShort => new string[] { "0", "65535" },
                AtomicType.UnsignedByte => new string[] { "0", "255" },
                AtomicType.PositiveInteger => new string[] { "1", null! },
                AtomicType.NonPositiveInteger => new string[] { null!, "0" },
                AtomicType.NegativeInteger => new string[] { null!, "-1" },
                _ => null,
        };
    }

    /// <summary>
    /// Like .getFacets(), but including the facets XSD Datatypes defines
    /// for the built-in derived types: <code>fractionDigits</code> 0 for
    /// <code>xs:integer</code> and all types derived from it, and the bounds of
    /// <code>xs:long</code>, <code>xs:int</code>, <code>xs:short</code>,
    /// <code>xs:byte</code>, the unsigned types and the
    /// (non-)positive/(non-)negative integer types. On each side a declared bound
    /// (inclusive or exclusive) replaces the built-in one, as a restriction can
    /// only narrow it; a declared <code>fractionDigits</code> replaces the
    /// built-in 0. The built-in pattern of <code>xs:integer</code> is not added.
    /// For list and union types this is the same as .getFacets().
    /// </summary>
    public XsdFacetsView EffectiveFacets
    {
        get
        {
            XsdFacetsView declared = Facets;
            if (this.type.variety != XsdVariety.Atomic)
                return declared;
            AtomicType prim = this.type.ResolvePrim();
            if (!prim.IsDerivedFrom(AtomicType.Integer))
                return declared;

            string? minIncl = declared.MinInclusive;
            string? maxIncl = declared.MaxInclusive;
            string[]? bounds = GetBuiltinBounds(prim);
            if (bounds != null)
            {
                if (minIncl == null && declared.MinExclusive == null)
                    minIncl = bounds[0];
                if (maxIncl == null && declared.MaxExclusive == null)
                    maxIncl = bounds[1];
            }
            return new XsdFacetsView(declared.Length, declared.MinLength, declared.MaxLength, minIncl, maxIncl, declared.MinExclusive, declared.MaxExclusive, declared.TotalDigits, declared.FractionDigits != null ? declared.FractionDigits : (0), declared.WhiteSpace, declared.Patterns, declared.ExplicitTimezone);
        }
    }


    public XsdName Name
    {
        get
        {
            if (!this.type.name.IsZero)
                return this.type.name;
            if (this.type.baseBuiltin && !this.type.declared && this.type.variety == XsdVariety.Atomic)
                return BuiltinBase;
            return XsdName.None;
        }
    }

    /// <summary>
    /// The built-in type this simple type ultimately rests on. For an atomic
    /// type that is the <code>xs:</code> name of the atomic type recorded on the
    /// first type of its base chain whose base is built-in (or that has no
    /// base), with <code>xs:anyAtomicType</code> (also the answer for a chain
    /// longer than 64 steps) reported as <code>xs:anySimpleType</code>. A list answers for its item type, or
    /// <code>xs:anySimpleType</code> without one; a union always answers
    /// <code>xs:anySimpleType</code>.
    /// </summary>
    public XsdName BuiltinBase
    {
        get
        {
            switch (this.type.variety)
            {
                case XsdVariety.List:
                    if (this.type.item != null)
                        return new XsdSimpleTypeView(this.view, this.type.item).BuiltinBase;
                    return AnySimpleType;
                case XsdVariety.Union:
                    return AnySimpleType;
                default:
                    AtomicType prim = this.type.ResolvePrim();
                    if (prim == AtomicType.AnyAtomicType)
                        return AnySimpleType;
                    return new XsdName(XsdConstants.NsXs, prim.LocalName);
            }
        }
    }

    /// <summary>Get the variety of the type.</summary>
    public XsdVariety Variety => this.type.variety;

    /// <summary>Get the type this one restricts.</summary>
    public XsdSimpleTypeView? Base => this.view.Simple(this.type.@base);

    /// <summary>Get the item type of a list type.</summary>
    public XsdSimpleTypeView? ItemType => this.view.Simple(this.type.item);

    /// <summary>Get the member types of a union type.</summary>
    public List<XsdSimpleTypeView> MemberTypes
    {
        get
        {
            List<XsdSimpleTypeView> ret = new();
            foreach (var member in this.type.members)
                ret.Add(this.view.Simple(member)!);
            return ret;
        }
    }

    /// <summary>Get the enumeration values in force.</summary>
    public List<string> Enumeration
    {
        get
        {
            XsdSimpleType? s = this.type;
            for (int n = 0; s != null && n < MaxChain; n++)
            {
                if (s.facets.hasEnum)
                    return s.facets.enumeration.Clone();
                s = s.@base;
            }
            return new();
        }
    }

    public override string ToString()
    {
        return "XsdSimpleTypeView[" + Name + "]";
    }
}
