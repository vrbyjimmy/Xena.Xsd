// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd;

/// <summary>IXdmElementDeclaration over a global XsdElementDecl.</summary>
sealed class XsdElementDeclaration : IXdmElementDeclaration
{
    private readonly XsdBridge bridge;
    private readonly XsdElementDecl decl;

    internal XsdElementDeclaration(XsdBridge bridge, XsdElementDecl decl)
    {
        this.bridge = bridge;
        this.decl = decl;
    }

    public XdmQName Name => new XdmQName(this.decl.name.Space, this.decl.name.Local);

    public IXdmTypeDefinition TypeDefinition => this.bridge.DefinitionOf(this.decl.type!);

    public bool IsNillable => this.decl.nillable;

    public bool IsAbstract => this.decl.@abstract;

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// This declaration itself is returned when the name equals its own name,
    /// whether it is abstract or not. Otherwise the name must be governed by the
    /// declaration through its substitution group (go-xslt
    /// <code>SubstitutesFor</code>, via XsdSchema.matchesElementName): the
    /// group is only expanded when this is the global declaration registered
    /// under its name, the member must not be abstract, and the
    /// <code>block</code> of the head as well as the derivation methods between
    /// the types must allow the substitution. The member is then wrapped in a new
    /// view. Returns <code>null</code> in every other case.
    /// </summary>
    public IXdmElementDeclaration? GetSubstitutionMember(XdmQName name)
    {
        XsdName wanted = XsdName.Of(name);
        if (this.decl.name.Equals(wanted))
            return this;
        // Go-xslt SubstitutesFor: the substitution group of the global
        // declaration, honouring abstract and block
        XsdSchema schema = this.bridge.Schema;
        if (schema.elements.Get(this.decl.name) != this.decl || !schema.MatchesElementName(this.decl, wanted))
            return null;
        XsdElementDecl? member = schema.elements.Get(wanted);
        return member == null ? null : new XsdElementDeclaration(this.bridge, member);
    }

    public override string ToString()
    {
        return "XsdElementDeclaration[" + this.decl.name + "]";
    }
}
