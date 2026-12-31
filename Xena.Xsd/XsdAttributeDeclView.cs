// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A global attribute declaration of the read-only component model (go-xslt
/// <code>AttributeDeclView</code>).
/// </summary>
public sealed class XsdAttributeDeclView
{
    private readonly XsdSchemaView view;
    private readonly XsdAttributeDecl decl;

    internal XsdAttributeDeclView(XsdSchemaView view, XsdAttributeDecl decl)
    {
        this.view = view;
        this.decl = decl;
    }

    /// <summary>Get the name of the declared attribute.</summary>
    public XsdName Name => this.decl.name;

    /// <summary>Get the documentation of the declaration.</summary>
    public List<XsdDocumentation> Documentation => this.decl.docs.Clone();

    /// <summary>Get the type of the declared attribute.</summary>
    public XsdSimpleTypeView? Type => this.view.Simple(this.decl.type);

    /// <summary>Get the default value of the declared attribute.</summary>
    public string? Default => this.decl.hasDefault ? decl.@default : null;

    /// <summary>Get the fixed value of the declared attribute.</summary>
    public string? Fixed => this.decl.hasFixed ? decl.@fixed : null;

    public override string ToString()
    {
        return "XsdAttributeDeclView[" + this.decl.name + "]";
    }
}
