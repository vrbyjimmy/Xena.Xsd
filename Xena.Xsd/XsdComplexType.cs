// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A compiled complex type - go-xslt <code>ComplexType</code>. Content model and
/// attributes are the definition at this derivation step; the effective
/// (post-derivation) values are computed on demand by
/// XsdSchema.effectiveParticle(XsdComplexType) and
/// XsdSchema.effectiveAttrs(XsdComplexType), which walk the base chain.
/// </summary>
sealed class XsdComplexType : IXsdType
{
    internal static readonly XsdName AnyTypeName = new XsdName(XsdConstants.NsXs, "anyType");

    /// <summary>The empty name for anonymous types.</summary>
    internal XsdName name = XsdName.None;

    internal XsdContentKind kind = XsdContentKind.Empty;
    internal List<XsdDocumentation> docs = new();
    /// <summary>The content type of simple content.</summary>
    internal XsdSimpleType? simpleType;
    /// <summary>This step's element or mixed content; <code>null</code> means empty.</summary>
    internal XsdParticle? particle;
    internal List<XsdAttributeUse> attrUses = new();
    internal XsdWildcard? attrWildcard;
    internal bool @abstract;

    /// <summary>The derivation base; <code>null</code> means implicitly xs:anyType.</summary>
    internal IXsdType? baseType;
    /// <summary><code>extension</code>, <code>restriction</code> or empty.</summary>
    internal string derivation = "";
    /// <summary>The derivation methods this type forbids as a base.</summary>
    internal HashSet<string> final = new();
    /// <summary>The derivation methods this type forbids for xsi:type substitution.</summary>
    internal HashSet<string> block = new();
    /// <summary>XSD 1.1 xs:assert of this step.</summary>
    internal List<XsdAssertion> asserts = new();
    /// <summary>XSD 1.1 {open content} declared at this step.</summary>
    internal XsdOpenContent? openContent;

    internal XsdComplexType()
    {}

    internal XsdComplexType(XsdName name)
    {
        this.name = name;
    }


    internal static XsdComplexType AnyType()
    {
        XsdComplexType ret = new XsdComplexType(AnyTypeName);
        ret.kind = XsdContentKind.Mixed;
        ret.particle = new XsdParticle(0, XsdConstants.Unbounded, XsdWildcard.AnyLax());
        ret.attrWildcard = XsdWildcard.AnyLax();
        return ret;
    }

    /// <summary>Copy every field of another type into this one (Go <code>*ct = *o</code>).</summary>
    internal void AssignFrom(XsdComplexType other)
    {
        this.name = other.name;
        this.kind = other.kind;
        this.docs = other.docs;
        this.simpleType = other.simpleType;
        this.particle = other.particle;
        this.attrUses = other.attrUses;
        this.attrWildcard = other.attrWildcard;
        this.@abstract = other.@abstract;
        this.baseType = other.baseType;
        this.derivation = other.derivation;
        this.final = other.final;
        this.block = other.block;
        this.asserts = other.asserts;
        this.openContent = other.openContent;
    }


    internal XsdComplexType ShallowCopy
    {
        get
        {
            XsdComplexType ret = new XsdComplexType();
            ret.AssignFrom(this);
            return ret;
        }
    }

    /// <summary>Reset to a fresh type with the given name.</summary>
    internal void Reset(XsdName name)
    {
        AssignFrom(new XsdComplexType(name));
    }

    internal bool IsAnyType => AnyTypeName.Equals(this.name);

    public override string ToString()
    {
        return "XsdComplexType[" + (this.name.IsZero ? "anonymous" : this.name.ToString()) + "]";
    }
}
