// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A complex type definition of the read-only component model (go-xslt
/// <code>ComplexTypeView</code>).
/// </summary>
public sealed class XsdComplexTypeView : IXsdTypeDefinitionView
{
    private const int MaxChain = 64;

    private readonly XsdSchemaView view;
    private readonly XsdComplexType type;

    internal XsdComplexTypeView(XsdSchemaView view, XsdComplexType type)
    {
        this.view = view;
        this.type = type;
    }

    public bool IsSimple => false;

    public XsdName Name => this.type.name;


    public XsdName BuiltinBase
    {
        get
        {
            XsdSimpleTypeView? st = SimpleContent;
            if (st != null)
                return st.BuiltinBase;
            return XsdComplexType.AnyTypeName;
        }
    }

    /// <summary>Check whether the complex type is abstract.</summary>
    public bool IsAbstract => this.type.@abstract;

    /// <summary>Get the documentation of the type.</summary>
    public List<XsdDocumentation> Documentation => this.type.docs.Clone();

    /// <summary>Get the base type.</summary>
    public IXsdTypeDefinitionView? Base => this.view.TypeDef(this.type.baseType);

    /// <summary>Get the derivation method.</summary>
    public string Derivation => this.type.derivation;

    /// <summary>Get the content kind.</summary>
    public XsdContentKind ContentKind => this.type.kind;

    /// <summary>Check whether the content is mixed.</summary>
    public bool IsMixed => this.type.kind == XsdContentKind.Mixed;

    /// <summary>Get the simple type of the character content.</summary>
    public XsdSimpleTypeView? SimpleContent
    {
        get
        {
            XsdComplexType c = this.type;
            for (int n = 0; c != null && n < MaxChain; n++)
            {
                if (c.kind == XsdContentKind.Simple && c.simpleType != null)
                    return this.view.Simple(c.simpleType);
                if (!(c.baseType is XsdComplexType @base))
                    return null;
                c = @base;
            }
            return null;
        }
    }

    /// <summary>Get the effective content model.</summary>
    public XsdParticleView? ContentModel
    {
        get
        {
            XsdParticle? p = this.view.Schema.EffectiveParticle(this.type);
            return p == null ? null : this.view.Particle(p);
        }
    }

    /// <summary>Get the particles of the content model.</summary>
    public List<XsdParticleView> ContentParticles
    {
        get
        {
            XsdParticleView? root = ContentModel;
            if (root == null)
                return new();
            if (root.Term is XsdModelGroupView group && root.MinOccurs == 1 && root.MaxOccurs == 1)
                return group.Particles.Clone();
            return [root];
        }
    }

    /// <summary>
    /// The effective attribute uses (after extension and restriction), in the
    /// order the schema computes them, prohibited uses included. A use's value
    /// constraint is its own default or fixed value; only when the use has
    /// neither are the referenced declaration's default and fixed value
    /// reported.
    /// </summary>
    public List<XsdAttributeUseView> Attributes
    {
        get
        {
            List<XsdAttributeUseView> ret = new();
            foreach (var use in this.view.Schema.EffectiveAttrs(this.type).Uses)
            {
                XsdUse useType = use.prohibited ? XsdUse.Prohibited : use.required ? XsdUse.Required : XsdUse.Optional;
                string? @default = use.hasDefault ? use.@default : null;
                string? @fixed = use.hasFixed ? use.@fixed : null;
                if (@default == null && @fixed == null)
                {
                    @default = use.decl!.hasDefault ? use.decl.@default : null!;
                    @fixed = use.decl.hasFixed ? use.decl.@fixed : null!;
                }
                ret.Add(new XsdAttributeUseView(use.docs.Clone(), this.view.Attr(use.decl!), use.decl!.name, this.view.Simple(use.decl.type), useType, @default, @fixed));
            }
            return ret;
        }
    }

    /// <summary>Get the effective attribute wildcard.</summary>
    public XsdWildcardView? AttributeWildcard
    {
        get
        {
            XsdWildcard? wc = this.view.Schema.EffectiveAttrs(this.type).Wildcard;
            return wc == null ? null : XsdSchemaView.Wildcard(wc);
        }
    }

    public override string ToString()
    {
        return "XsdComplexTypeView[" + this.type.name + "]";
    }
}
