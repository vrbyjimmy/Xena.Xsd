// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// An element declaration of the read-only component model (go-xslt
/// <code>ElementView</code>).
/// </summary>
public sealed class XsdElementView : IXsdTermView
{
    private readonly XsdSchemaView view;
    private readonly XsdElementDecl decl;

    internal XsdElementView(XsdSchemaView view, XsdElementDecl decl)
    {
        this.view = view;
        this.decl = decl;
    }

    /// <summary>Get the name of the declared element.</summary>
    public XsdName Name => this.decl.name;

    /// <summary>Get the documentation of the declaration.</summary>
    public List<XsdDocumentation> Documentation => this.decl.docs.Clone();

    /// <summary>Get the declared type.</summary>
    public IXsdTypeDefinitionView Type
    {
        get
        {
            IXsdTypeDefinitionView? ret = this.view.TypeDef(this.decl.type);
            return ret != null ? ret : this.view.AnyTypeView();
        }
    }

    /// <summary>Check whether the element declaration is nillable.</summary>
    public bool IsNillable => this.decl.nillable;

    /// <summary>Check whether the element declaration is abstract.</summary>
    public bool IsAbstract => this.decl.@abstract;

    /// <summary>Get the substitution group heads of this element.</summary>
    public List<XsdName> SubstitutionGroups => new(this.decl.substGroups);

    /// <summary>Get the default value of the declared element.</summary>
    public string? Default => this.decl.hasDefault ? decl.@default : null;

    /// <summary>Get the fixed value of the declared element.</summary>
    public string? Fixed => this.decl.hasFixed ? decl.@fixed : null;

    public override string ToString()
    {
        return "XsdElementView[" + this.decl.name + "]";
    }
}
