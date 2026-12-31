// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd;

/// <summary>IXdmAttributeDeclaration over a global XsdAttributeDecl.</summary>
sealed class XsdAttributeDeclaration : IXdmAttributeDeclaration
{
    private readonly XsdBridge bridge;
    private readonly XsdAttributeDecl decl;

    internal XsdAttributeDeclaration(XsdBridge bridge, XsdAttributeDecl decl)
    {
        this.bridge = bridge;
        this.decl = decl;
    }

    public XdmQName Name => new XdmQName(this.decl.name.Space, this.decl.name.Local);

    public IXdmTypeDefinition TypeDefinition => this.bridge.DefinitionOf(this.decl.type);

    public override string ToString()
    {
        return "XsdAttributeDeclaration[" + this.decl.name + "]";
    }
}
