// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Fn;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Compiles complex types, particles, local declarations, wildcards and attribute uses (the parsing
/// half of go-xslt <code>structure.go</code>, plus the parse entry points of <code>xsd11.go</code>).
/// </summary>
sealed class XsdComponentParser
{
    private readonly XsdCompiler c;

    internal XsdComponentParser(XsdCompiler compiler)
    {
        this.c = compiler;
    }

    /// <summary>
    /// go-xslt <code>checkFacetsBeforeAttrs</code>: in a simpleContent restriction every constraining
    /// facet (and the inline simple type) must precede the attribute uses.
    /// </summary>
    private static void CheckFacetsBeforeAttrs(IXdmNode body)
    {
        bool seenAttr = false;
        foreach (var child in XsdNodes.Children(body))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string local = XsdNodes.LocalName(child);
            switch (local)
            {
                case "attribute":
                case "attributeGroup":
                case "anyAttribute":
                    seenAttr = true;
                    break;
                case "annotation":
                case "assert":
                    // order-neutral here
                    break;
                case "simpleType":
                    if (seenAttr)
                        throw XsdCompiler.Invalid("", "xs:simpleType must precede attribute declarations");
                    break;
                default:
                    if (seenAttr)
                        throw XsdCompiler.Invalid("", "facet xs:" + local + " must precede attribute declarations");
                    break;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>occursOf</code>: minOccurs and maxOccurs (default 1). The values are
    /// whitespace-collapsed first (both are typed as <code>xs:nonNegativeInteger</code> or
    /// <code>unbounded</code>).
    /// </summary>
    private static int[] OccursOf(IXdmNode node)
    {
        int minCount = 1;
        string? minText = XsdNodes.Attr(node, "minOccurs");
        if (minText != null)
            minCount = XsdLexHelper.AtoiOr(minText);
        int maxCount = 1;
        string? maxText = XsdNodes.Attr(node, "maxOccurs");
        if (maxText != null)
            maxCount = "unbounded".Equals(XsdWhiteSpace.CollapseText(maxText)) ? XsdConstants.Unbounded : XsdLexHelper.AtoiOr(maxText);
        return new int[] { minCount, maxCount };
    }

    /// <summary>
    /// go-xslt <code>hasFacetChildren</code>: whether the element has an XSD child element other than
    /// xs:annotation, xs:attribute, xs:attributeGroup, xs:anyAttribute and xs:simpleType. In a
    /// simpleContent restriction such a child is a constraining facet (xs:assert counts as well).
    /// </summary>
    private static bool HasFacetChildren(IXdmNode node)
    {
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            switch (XsdNodes.LocalName(child))
            {
                case "annotation":
                case "attribute":
                case "attributeGroup":
                case "anyAttribute":
                case "simpleType":
                    break;
                default:
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>excludeNS</code>: the list without the dropped namespace and without the absent
    /// namespace.
    /// </summary>
    private static List<string> ExcludeNS(List<string> list, string drop)
    {
        List<string> ret = new();
        foreach (var ns in list)
            if (!ns.Equals(drop) && ns.Length != 0)
                ret.Add(ns);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>builtinXMLAttr</code> / <code>builtinXLinkAttr</code>: the attributes of the XML
    /// and XLink namespaces any schema may reference without an import.
    /// </summary>
    private static XsdAttributeDecl? BuiltinAttrDecl(XsdName name)
    {
        AtomicType? type = null;
        if (XsdConstants.NsXml.Equals(name.Space))
            switch (name.Local)
            {
                case "base":
                    type = AtomicType.AnyUri;
                    break;
                case "id":
                    type = AtomicType.Id;
                    break;
                case "lang":
                case "space":
                    // modelled as string
                    type = AtomicType.String;
                    break;
                default:
                    break;
            }
        else
            if (XsdConstants.NsXlink.Equals(name.Space))
                switch (name.Local)
                {
                    case "href":
                    case "role":
                    case "arcrole":
                        type = AtomicType.AnyUri;
                        break;
                    case "title":
                        type = AtomicType.String;
                        break;
                    case "type":
                    case "show":
                    case "actuate":
                        type = AtomicType.Token;
                        break;
                    case "label":
                    case "from":
                    case "to":
                        type = AtomicType.NCName;
                        break;
                    default:
                        break;
                }
        return type == null ? null : new XsdAttributeDecl(name, XsdSimpleType.Builtin(type.Value));
    }

    /// <summary>
    /// go-xslt <code>localTargetNS</code>: the XSD 1.1 @targetNamespace of a local element or
    /// attribute declaration.
    /// </summary>
    private string? LocalTargetNS(IXdmNode node)
    {
        string? value = XsdNodes.Attr(node, "targetNamespace");
        if (value == null)
            return null;
        if (this.c.IsXsd10)
            throw XsdCompiler.Invalid("src-element", "@targetNamespace on a local declaration is an XSD 1.1 feature");
        string v = XsdWhiteSpace.CollapseText(value);
        if (v.Equals(this.c.tns))
            return v;
        if (XsdNodes.HasAttr(node, "form"))
            throw XsdCompiler.Invalid("src-element", "@targetNamespace and @form are mutually exclusive");
        for (IXdmNode? n = node.Parent; n != null && n.IsElement; n = n.Parent)
        {
            if (!XsdNodes.IsXSElement(n))
                continue;
            switch (XsdNodes.LocalName(n))
            {
                case "restriction":
                {
                    // A restriction of xs:anyType is no restriction context at all
                    string? @base = XsdNodes.Attr(n, "base");
                    if (@base != null && XsdComplexType.AnyTypeName.Equals(XsdNodes.ResolveQName(n, @base)))
                        throw XsdCompiler.Invalid("src-element", "a targetNamespace-divergent local declaration requires a restriction of a real base type");
                    return v;
                }
                case "extension":
                case "complexType":
                case "schema":
                    throw XsdCompiler.Invalid("src-element", "a local declaration may take a different targetNamespace only inside a restriction");
                default:
                    break;
            }
        }
        throw XsdCompiler.Invalid("src-element", "a local declaration may take a different targetNamespace only inside a restriction");
    }

    /// <summary>
    /// go-xslt <code>parseOpenContent</code>: an xs:openContent or xs:defaultOpenContent. The
    /// wildcard's processContents defaults to lax.
    /// </summary>
    private XsdOpenContent ParseOpenContent(IXdmNode node)
    {
        string? modeAttr = XsdNodes.Attr(node, "mode");
        string mode = modeAttr == null ? XsdOpenContent.ModeInterleave : XsdWhiteSpace.CollapseText(modeAttr);
        if (XsdOpenContent.ModeNone.Equals(mode))
            return new XsdOpenContent(XsdOpenContent.ModeNone, null);
        IXdmNode? any = XsdNodes.FirstXSChild(node, "any");
        if (any == null)
            throw XsdCompiler.Invalid("", "xs:openContent with mode " +
                XsdLexHelper.Quote(mode) +
                " requires an xs:any child");
        XsdWildcard wc = ParseWildcard(any);
        if (wc.process.Length == 0)
            wc.process = XsdWildcard.ProcessLax;
        return new XsdOpenContent(mode, wc);
    }

    /// <summary>
    /// go-xslt <code>applyOpenContent</code>: set a complex type's {open content} (XSD 1.1): an
    /// explicit xs:openContent in one of the bodies wins; otherwise the document's
    /// xs:defaultOpenContent applies - never to simple content, and to an empty effective content type
    /// only with appliesToEmpty="true" (XSD 1.1 Part 1, 3.4.2.3.3 and 3.17.2). Under 1.0 nothing
    /// happens.
    /// </summary>
    private void ApplyOpenContent(XsdComplexType ct, params IXdmNode[] bodies)
    {
        if (!this.c.IsXsd11)
            return;
        foreach (var body in bodies)
            if (body != null)
            {
                IXdmNode? oc = XsdNodes.FirstXSChild(body, "openContent");
                if (oc != null)
                {
                    ct.openContent = ParseOpenContent(oc);
                    return;
                }
            }
        XsdSchemaDocument? sd = this.c.curDoc;
        if (sd == null || sd.defaultOpenNode == null || ct.kind == XsdContentKind.Simple)
            return;
        // An empty content type (no particle content, not mixed - an empty
        // xs:sequence counts) takes the default only with appliesToEmpty="true";
        // mixed with an empty particle is not empty
        if (ct.kind != XsdContentKind.Mixed &&
            XsdComponentChecks.IsEmptyParticle(this.c.schema!.EffectiveParticle(ct)) &&
            !XsdNodes.BoolAttrTrue(sd.defaultOpenNode, "appliesToEmpty"))
            return;
        ct.openContent = ParseOpenContent(sd.defaultOpenNode);
    }

    /// <summary>
    /// go-xslt <code>applyDefaultAttrs</code>: merge the document-wide xs:schema/@defaultAttributes
    /// group into a complex type unless it opts out (XSD 1.1).
    /// </summary>
    private void ApplyDefaultAttrs(XsdComplexType ct, IXdmNode node)
    {
        XsdSchemaDocument? sd = this.c.curDoc;
        if (!this.c.IsXsd11 ||
            sd == null ||
            !sd.hasDefaultAttrs ||
            XsdNodes.AttrIs(node, "defaultAttributesApply", "false"))
            return;
        XsdAttributeGroup? ag = this.c.attrGroups.Get(sd.defaultAttrs);
        if (ag == null)
            throw XsdCompiler.Invalid("src-resolve", "defaultAttributes group " + sd.defaultAttrs + " does not resolve");
        Dictionary<XsdName, XsdAttributeUse> seen = new();
        foreach (var use in ct.attrUses)
            seen[use.decl!.name] = use;
        List<XsdAttributeUse> uses = new(ct.attrUses);
        foreach (var use in ag.uses)
        {
            XsdAttributeUse? prev = seen.GetValueOrDefault(use.decl!.name);
            // The same attribute use, as when the type refers to the default group
            // itself, is no second one (ct-props-correct.4 speaks of two distinct
            // attribute uses)
            if (prev == use)
                continue;
            if (prev != null)
                throw XsdCompiler.Invalid("ct-props-correct.4", "attribute " +
                    use.decl.name +
                    " appears both on the type and in the defaultAttributes group");
            uses.Add(use);
        }
        ct.attrUses = uses;
        if (ag.wildcard != null)
            ct.attrWildcard = IntersectWildcards(ct.attrWildcard, ag.wildcard, true)!;
    }

    /// <summary>
    /// go-xslt <code>parseAttrUse</code>: build the attribute use of a local xs:attribute (XSD 1.1
    /// Part 1, 3.2.2.2, 3.2.2.3 and 3.5).
    /// 
    /// With <code>ref</code> the global declaration is looked up (src-resolve if its namespace is not
    /// imported), then under the chameleon-adjusted name, then among the built-in xml:* and xlink:*
    /// attributes; an unresolved reference, or <code>ref</code> together with <code>name</code> or
    /// <code>type</code>, is a schema error. Without <code>ref</code> a new local declaration is made:
    /// the name must be an NCName (src-attribute); the namespace is the target namespace if
    /// <code>form</code> is "qualified" or, without <code>form</code>, if attributeFormDefault is
    /// qualified, and is overridden by a 1.1 local <code>targetNamespace</code>; the XSI namespace is
    /// rejected (no-xsi).
    /// 
    /// {inheritable} comes from the use's own attribute, else from the declaration; <code>use</code>,
    /// <code>default</code> and <code>fixed</code> are recorded. Prohibited together with fixed is a
    /// src-attribute error under 1.1, while under 1.0 the prohibition is dropped. A use without a
    /// value constraint of its own takes the declaration's fixed or default value. If the declaration
    /// is fixed, the use may neither give a default nor a different fixed value (au-props-correct.2).
    /// Finally the value constraint is checked against the declaration's type.
    /// </summary>
    private XsdAttributeUse ParseAttrUse(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdAttributeUse use = new XsdAttributeUse();
        use.docs = this.c.DocsOf(node);
        use.msgs = XsdMessages.MessagesOf(node);
        // Use-level {inheritable}: an explicit attribute on the use wins
        string? useInheritable = XsdNodes.Attr(node, "inheritable");
        string? @ref = XsdNodes.Attr(node, "ref");
        if (@ref != null)
        {
            if (XsdNodes.HasAttr(node, "name"))
                throw XsdCompiler.Invalid("", "xs:attribute has both ref and name");
            if (XsdNodes.HasAttr(node, "type"))
                throw XsdCompiler.Invalid("", "xs:attribute ref cannot also have a type");
            XsdName refName = XsdNodes.ResolveQName(node, @ref);
            XsdAttributeDecl? decl = this.c.schema!.attributes.Get(refName);
            if (decl != null && !this.c.ReachableNS(refName.Space))
                throw XsdCompiler.Invalid("src-resolve", "attribute " + refName + " is in a namespace this schema does not import");
            if (decl == null)
            {
                // The XML and XLink namespaces provide built-in attributes
                decl = BuiltinAttrDecl(refName)!;
                if (decl == null)
                    throw XsdCompiler.Invalid("", "unresolved attribute ref " + @ref);
            }
            use.decl = decl;
        }
        else
        {
            string name = XsdNodes.DeclName(node);
            if (name.Length == 0 || !XsdLexHelper.IsNCName(name))
                throw XsdCompiler.Invalid("src-attribute", "local xs:attribute requires a valid NCName name or a ref (got " +
                    XsdLexHelper.Quote(name) +
                    ")");
            string ns = "";
            string? form = XsdNodes.Attr(node, "form");
            if (form != null)
            {
                if ("qualified".Equals(form))
                    ns = this.c.tns;
            }
            else
                if (this.c.attributeQualified)
                    ns = this.c.tns;
            string? localTNS = LocalTargetNS(node);
            if (localTNS != null)
                ns = localTNS;
            // no-xsi: an attribute declaration may not target the XSI namespace
            if (XsdConstants.NsXsi.Equals(ns))
                throw XsdCompiler.Invalid("no-xsi", "an attribute declaration cannot target the XSI namespace");
            XsdSimpleType type = this.c.AttributeType(node);
            XsdAttributeDecl decl = new XsdAttributeDecl(new XsdName(ns, name), type);
            decl.inheritable = XsdNodes.BoolAttrTrue(node, "inheritable");
            decl.docs = use.docs;
            decl.msgs = use.msgs;
            use.decl = decl;
        }
        if (useInheritable != null)
        {
            string s = XsdWhiteSpace.CollapseText(useInheritable);
            use.inheritable = "true".Equals(s) || "1".Equals(s);
        }
        else
            use.inheritable = use.decl.inheritable;
        string useText = XsdNodes.AttrOrEmpty(node, "use");
        if ("required".Equals(useText))
            use.required = true;
        else
            if ("prohibited".Equals(useText))
                use.prohibited = true;
        string? @default = XsdNodes.Attr(node, "default");
        if (@default != null)
        {
            use.@default = @default;
            use.hasDefault = true;
        }
        string? @fixed = XsdNodes.Attr(node, "fixed");
        if (@fixed != null)
        {
            use.@fixed = @fixed;
            use.hasFixed = true;
        }
        if (use.hasDefault || use.hasFixed)
            use.valueConstraintScope = XsdNodes.NamespaceScopeOf(node);
        if (use.prohibited && use.hasFixed)
        {
            // XSD 1.1 makes prohibited + fixed a schema error; in 1.0 the fixed use
            // survives and the prohibition is dropped (attP031)
            if (this.c.IsXsd11)
                throw XsdCompiler.Invalid("src-attribute", "attribute " + use.decl.name + " cannot be both prohibited and fixed");
            use.prohibited = false;
        }
        // A reference with no value constraint of its own inherits the
        // declaration's
        if (!use.hasDefault && !use.hasFixed)
        {
            if (use.decl.hasFixed)
            {
                use.@fixed = use.decl.@fixed;
                use.hasFixed = true;
            }
            else
                if (use.decl.hasDefault)
                {
                    use.@default = use.decl.@default;
                    use.hasDefault = true;
                }
            use.valueConstraintScope = use.decl.valueConstraintScope;
        }
        // au-props-correct.2: a reference may repeat the declaration's fixed value
        // but not change it, nor turn it into a default
        if (use.decl.hasFixed)
        {
            if (use.hasDefault)
                throw XsdCompiler.Invalid("au-props-correct.2", "attribute " +
                    use.decl.name +
                    " is fixed in its declaration and cannot take a default");
            if (use.hasFixed &&
                !XsdSimpleTypeValidator.SameFixed(use.decl.type, use.@fixed, use.valueConstraintScope, use.decl.@fixed, use.decl.valueConstraintScope, this.c.version))
                throw XsdCompiler.Invalid("au-props-correct.2", "attribute " +
                    use.decl.name +
                    " must keep the fixed value of its declaration");
        }
        this.c.CheckValueConstraint(use.decl.type, node);
        return use;
    }

    /// <summary>
    /// go-xslt <code>parseAttributes</code>: the attribute uses and the attribute wildcard that are
    /// direct children of a complexType, extension, restriction or attributeGroup. The wildcard is the
    /// complete wildcard: the intersection of the local xs:anyAttribute and the wildcards of the
    /// referenced attribute groups, with the processContents of the local one, or, without a local
    /// one, of the first group wildcard.
    /// </summary>
    private XsdEffectiveAttributes ParseAttributes(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdAttributeUse> uses = new();
        XsdWildcard? wc = null;
        XsdWildcard? localWC = null;
        // The uses by name: {attribute uses} is a set (1.1 section 3.4.2.4), so
        // one use reached through two attribute groups is there once
        Dictionary<XsdName, XsdAttributeUse> seen = new();
        foreach (var child in XsdNodes.Children(node))
        {
            if (XsdNodes.IsXS(child, "attribute"))
            {
                XsdAttributeUse use = ParseAttrUse(child);
                if (seen.PutIfAbsent(use.decl!.name, use) != null)
                    throw XsdCompiler.Invalid("", "duplicate attribute " + use.decl.name);
                uses.Add(use);
            }
            else
                if (XsdNodes.IsXS(child, "attributeGroup"))
                {
                    string? @ref = XsdNodes.Attr(child, "ref");
                    if (@ref == null)
                        throw XsdCompiler.Invalid("", "attributeGroup without a ref");
                    XsdName aGName = XsdNodes.ResolveQName(child, @ref);
                    XsdAttributeGroup? ag = this.c.attrGroups.Get(aGName);
                    if (ag != null && !this.c.ReachableNS(aGName.Space))
                        throw XsdCompiler.Invalid("src-resolve", "attributeGroup " + aGName + " is in a namespace this schema does not import");
                    XsdAttributeGroup? orig = this.c.redefineAttrGroup.GetValueOrDefault(aGName);
                    if (orig != null && XsdCompiler.WithinRedefine(child))
                    {
                        // Redefined attributeGroup self-reference
                        ag = orig;
                    }
                    if (ag == null)
                        throw XsdCompiler.Invalid("", "unresolved attributeGroup ref " + @ref);
                    // ct-props-correct.4: two distinct attribute uses of the same name,
                    // however they are reached, are an error; the same use reached again
                    // is no second one
                    foreach (var groupUse in ag.uses)
                    {
                        XsdAttributeUse? prev = seen.PutIfAbsent(groupUse.decl!.name, groupUse);
                        if (prev == null)
                            uses.Add(groupUse);
                        else
                            if (prev != groupUse)
                                throw XsdCompiler.Invalid("ct-props-correct.4", "duplicate attribute " + groupUse.decl.name);
                    }
                    wc = IntersectWildcards(wc, ag.wildcard, this.c.IsXsd11)!;
                }
                else
                    if (XsdNodes.IsXS(child, "anyAttribute"))
                        localWC = ParseWildcard(child);
        }
        // The complete wildcard (XSD 1.1 Part 1, 3.6.2.2; 1.0 3.4.2): the local
        // wildcard comes first, so its processContents wins; without one, that of
        // the first group wildcard
        if (localWC != null)
            wc = IntersectWildcards(localWC, wc, this.c.IsXsd11)!;
        return new XsdEffectiveAttributes(uses, wc);
    }

    /// <summary>go-xslt <code>parseLocalElement</code>: a local declaration or a reference.</summary>
    private XsdElementDecl ParseLocalElement(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string? @ref = XsdNodes.Attr(node, "ref");
        if (@ref != null)
        {
            if (XsdNodes.HasAttr(node, "name"))
                throw XsdCompiler.Invalid("", "xs:element has both ref and name");
            if (XsdNodes.HasAttr(node, "targetNamespace"))
                throw XsdCompiler.Invalid("src-element", "xs:element ref cannot carry targetNamespace");
            if (XsdNodes.HasAttr(node, "type"))
                throw XsdCompiler.Invalid("", "xs:element ref cannot also have a type");
            XsdName refName = XsdNodes.ResolveQName(node, @ref);
            XsdElementDecl? refDecl = this.c.schema!.elements.Get(refName);
            if (refDecl != null)
            {
                if (!this.c.ReachableNS(refName.Space))
                    throw XsdCompiler.Invalid("src-resolve", "element " + refName + " is in a namespace this schema does not import");
                return refDecl;
            }
            throw XsdCompiler.Invalid("", "unresolved element ref " + refName);
        }
        string name = XsdNodes.DeclName(node);
        if (name.Length == 0 || !XsdLexHelper.IsNCName(name))
            throw XsdCompiler.Invalid("src-element", "local xs:element requires a valid NCName name or a ref (got " +
                XsdLexHelper.Quote(name) +
                ")");
        string ns = "";
        string? form = XsdNodes.Attr(node, "form");
        if (form != null)
        {
            if ("qualified".Equals(form))
                ns = this.c.tns;
        }
        else
            if (this.c.elementQualified)
                ns = this.c.tns;
        string? localTNS = LocalTargetNS(node);
        if (localTNS != null)
            ns = localTNS;
        XsdElementDecl decl = new XsdElementDecl(new XsdName(ns, name));
        this.c.FillElementCommon(decl, node);
        // A local element's fixed/default must fit its type
        this.c.CheckElementValue(decl, node);
        decl.@abstract = XsdNodes.AttrIs(node, "abstract", "true");
        decl.constraints = this.c.identity.ParseIdentityConstraints(node);
        decl.alternatives = ParseAlternatives(node);
        if (decl.alternatives.Count != 0)
            this.c.alternated.Add(decl);
        return decl;
    }

    /// <summary>go-xslt <code>parseModelGroup</code>: a sequence, choice or all.</summary>
    private XsdModelGroup ParseModelGroup(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdModelGroup mg = new XsdModelGroup();
        mg.msgs = XsdMessages.MessagesOf(node);
        mg.compositor = (XsdNodes.LocalName(node)) switch
        {
            "choice" => XsdCompositor.Choice,
                "all" => XsdCompositor.All,
                _ => XsdCompositor.Sequence,
        };
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            switch (XsdNodes.LocalName(child))
            {
                case "element":
                case "group":
                case "sequence":
                case "choice":
                case "any":
                {
                    // A particle with maxOccurs="0" is no component (3.9.2), so no
                    // model group holds one: the matchers, the automata and the UPA
                    // and restriction checks rely on that (a choice with such a branch
                    // is not emptiable through it)
                    XsdParticle? particle = ParseParticle(child);
                    if (particle.max != 0)
                        mg.particles.Add(particle);
                    break;
                }
                default:
                    break;
            }
        }
        return mg;
    }

    /// <summary>
    /// go-xslt <code>parseContentModel</code>: the particle of the model-group or group-reference
    /// child, or <code>null</code>.
    /// </summary>
    private XsdParticle? ParseContentModel(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            switch (XsdNodes.LocalName(child))
            {
                case "sequence":
                case "choice":
                case "all":
                case "group":
                    return ParseParticle(child);
                default:
                    break;
            }
        }
        return null;
    }

    /// <summary>
    /// go-xslt <code>parseSimpleContent</code>: fill a complex type with simple content from its
    /// xs:simpleContent child (XSD 1.1 Part 1, 3.4.2.2). The kind becomes simple; the derivation is
    /// extension if an xs:extension child exists, else restriction; neither is a schema error.
    /// 
    /// For a restriction, facets must precede the attribute declarations, and a base whose simple
    /// content type is xs:anySimpleType cannot be restricted without an inline xs:simpleType (raised
    /// as src-ct.2; under 1.0 only if the restriction has facets). For an extension of a simple type,
    /// that type's {final} must not contain extension (cos-ct-extends.2.2).
    /// 
    /// The simple content type is the inline xs:simpleType if present (a list or union inline type
    /// restricting an atomic, non-anyAtomicType base content type is rejected with
    /// derivation-ok-restriction.5.1.1), else the base's simple content type, narrowed by the facets
    /// of a restriction into a new anonymous type, else xs:anySimpleType if the base has none. The
    /// attribute uses, attribute wildcard and assertions are taken from the extension or restriction.
    /// </summary>
    private void ParseSimpleContent(XsdComplexType ct, IXdmNode sc)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ct.kind = XsdContentKind.Simple;
        IXdmNode? ext = XsdNodes.FirstXSChild(sc, "extension");
        IXdmNode? res = XsdNodes.FirstXSChild(sc, "restriction");
        IXdmNode? body = ext;
        ct.derivation = XsdDerivation.Extension;
        if (body == null)
        {
            body = res!;
            ct.derivation = XsdDerivation.Restriction;
        }
        if (body == null)
            throw XsdCompiler.Invalid("", "simpleContent without extension/restriction");
        if (res != null)
        {
            // The simpleContent restriction orders facets strictly before attributes
            CheckFacetsBeforeAttrs(body);
        }
        IXsdType @base = this.c.ResolveType(body, XsdNodes.AttrOrEmpty(body, "base"));
        // A simpleContent restriction starting from ur-type content has no value
        // space to restrict (1.1 always, 1.0 when it constrains with facets); an
        // inline xs:simpleType legitimises it
        if (res != null && XsdNodes.FirstXSChild(body, "simpleType") == null)
        {
            XsdSimpleType? bst2 = SimpleContentType(@base);
            if (XsdSimpleType.IsURTypeOf(bst2) && (this.c.IsXsd11 || HasFacetChildren(body)))
                throw XsdCompiler.Invalid("src-ct.2", "a simpleContent restriction cannot start from xs:anySimpleType content");
        }
        // cos-ct-extends 1.5: a simple base whose {final} contains extension bars
        // a simpleContent extension
        if (@base is XsdSimpleType bst && XsdDerivation.Extension.Equals(ct.derivation))
            XsdSimpleTypeParser.CheckSimpleFinal(bst, XsdDerivation.Extension);
        ct.baseType = @base;
        // Effective simple type: an inline restriction simple type, else the
        // base's
        XsdSimpleType? simple = SimpleContentType(@base);
        IXdmNode? inline = XsdNodes.FirstXSChild(body, "simpleType");
        if (inline != null)
        {
            XsdSimpleType st = new XsdSimpleType();
            this.c.simpleTypes.ParseSimpleTypeInto(st, inline);
            // derivation-ok-restriction 5.1.1: checked once every type is complete
            if (XsdDerivation.Restriction.Equals(ct.derivation))
                this.c.inlinedSimpleTypes.Add(new XsdCompiler.InlinedSimple(st, @base));
            simple = st;
        }
        if (simple != null)
        {
            // A restriction may narrow the simple type with facets: the inline one,
            // or else the base's (3.4.2)
            ct.simpleType = simple;
            if (res != null && HasFacetChildren(body))
            {
                XsdSimpleType nst = new XsdSimpleType();
                XsdSimpleTypeParser.LinkBase(nst, simple);
                this.c.simpleTypes.RestrictSimple(nst, body);
                ct.simpleType = nst;
            }
        }
        else
            ct.simpleType = XsdSimpleType.AnySimpleType();
        XsdEffectiveAttributes attrs = ParseAttributes(body);
        ct.attrUses = attrs.Uses;
        ct.attrWildcard = attrs.Wildcard!;
        ct.asserts = ParseAsserts(body);
    }

    /// <summary>
    /// go-xslt <code>parseComplexContent</code>: fill a complex type with complex content from its
    /// xs:complexContent child (XSD 1.1 Part 1, 3.4.2.3). Under 1.1 a <code>mixed</code> on both
    /// xs:complexType and xs:complexContent must agree (raised as src-ct.5). The derivation is
    /// extension if an xs:extension child exists, else restriction; neither is a schema error. The
    /// base type, the particle (checked for consistent element declarations), the attribute uses, the
    /// attribute wildcard and the assertions come from the extension or restriction. The kind is mixed
    /// if either <code>mixed</code> says so, else element-only; an extension that adds no particle to
    /// a mixed complex base stays mixed. Last the open content is applied.
    /// </summary>
    private void ParseComplexContent(XsdComplexType ct, IXdmNode cc, bool mixedIn)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool mixed = mixedIn;
        // src-ct.5 (1.1): @mixed on complexType and complexContent must agree
        if (this.c.IsXsd11)
        {
            string? ccm = XsdNodes.Attr(cc, "mixed");
            string? ctm = cc.Parent == null ? null : XsdNodes.Attr(cc.Parent, "mixed");
            if (ccm != null && ctm != null)
            {
                string aText = XsdWhiteSpace.CollapseText(ccm);
                string bText = XsdWhiteSpace.CollapseText(ctm);
                bool aFlag = "true".Equals(aText) || "1".Equals(aText);
                bool bFlag = "true".Equals(bText) || "1".Equals(bText);
                if (aFlag != bFlag)
                    throw XsdCompiler.Invalid("src-ct.5", "conflicting @mixed on complexType and complexContent");
            }
        }
        if (XsdNodes.BoolAttrTrue(cc, "mixed"))
            mixed = true;
        IXdmNode? ext = XsdNodes.FirstXSChild(cc, "extension");
        IXdmNode? res = XsdNodes.FirstXSChild(cc, "restriction");
        IXdmNode? body = ext;
        ct.derivation = XsdDerivation.Extension;
        if (body == null)
        {
            body = res!;
            ct.derivation = XsdDerivation.Restriction;
        }
        if (body == null)
            throw XsdCompiler.Invalid("", "complexContent without extension/restriction");
        IXsdType @base = this.c.ResolveType(body, XsdNodes.AttrOrEmpty(body, "base"));
        ct.baseType = @base;
        ct.particle = ParseContentModel(body)!;
        XsdComponentChecks.CheckElementConsistency(ct.particle);
        XsdEffectiveAttributes attrs = ParseAttributes(body);
        ct.attrUses = attrs.Uses;
        ct.attrWildcard = attrs.Wildcard!;
        ct.asserts = ParseAsserts(body);
        ct.kind = mixed ? XsdContentKind.Mixed : XsdContentKind.ElementOnly;
        // An extension that adds only attributes inherits a mixed base's content
        // type verbatim (XSD 3.4.2 clause 2.3.1)
        if (XsdDerivation.Extension.Equals(ct.derivation) &&
            ct.particle == null &&
            !mixed &&
            @base is XsdComplexType bc &&
                bc.kind == XsdContentKind.Mixed)
            ct.kind = XsdContentKind.Mixed;
        ApplyOpenContent(ct, body);
    }

    /// <summary>go-xslt <code>simpleContentType</code>: the simple content type of a type.</summary>
    internal static XsdSimpleType? SimpleContentType(IXsdType? type)
    {
        if (type is XsdSimpleType st)
            return st;
        if (type is XsdComplexType ct)
            return ct.simpleType;
        return null;
    }

    /// <summary>
    /// go-xslt <code>intersectWildcards</code>: the complete attribute wildcard is the intersection of
    /// the own one and those of the referenced groups (XSD 1.1 Part 1, 3.6.2.2 and 3.10.6.4).
    /// 
    /// A <code>null</code> operand yields the other one, and if either operand is a union (has parts)
    /// <code>aA</code> is returned unchanged. Otherwise a new wildcard is built: processContents is
    /// that of <code>aA</code> (the caller passes the local wildcard or the first group wildcard
    /// first); the notNamespace sets, the notQName names, the <code>##defined</code> flag and its
    /// names are united. The namespace constraint is the other operand's if one is <code>##any</code>;
    /// two <code>##other</code> of the same target namespace stay <code>##other</code>; of different
    /// ones they are, under 1.1, <code>##other</code> that also excludes the second target namespace
    /// (3.10.6.4 clause 4: the union of the excluded sets); under 1.0 the one of a non-absent target
    /// namespace if the other's is absent, and not expressible if both are non-absent (1.0 3.10.6
    /// clause 5 with Errata E1-10); <code>##other</code> with a list keeps the list members that are
    /// neither the <code>##other</code> target namespace nor absent; two lists keep the members of
    /// <code>aA</code> also in <code>aB</code>.
    /// </summary>
    internal static XsdWildcard? IntersectWildcards(XsdWildcard? a, XsdWildcard? b, bool xsd11)
    {
        if (a == null)
            return b;
        if (b == null)
            return a;
        if (a.parts.Count != 0 || b.parts.Count != 0)
        {
            // A union operand: leave the already computed result alone
            return a;
        }
        XsdWildcard ret = new XsdWildcard();
        // The first operand's processContents (3.6.2.2)
        ret.process = a.process;
        ret.targetNS = a.targetNS;
        ret.notNS.AddRange(a.notNS);
        ret.notNS.AddRange(b.notNS);
        ret.notNames.AddRange(a.notNames);
        ret.notNames.AddRange(b.notNames);
        // ##defined survives an intersection when either operand carries it
        ret.notDefined = a.notDefined || b.notDefined;
        ret.notDefNames.AddRange(a.notDefNames);
        ret.notDefNames.AddRange(b.notDefNames);
        if (XsdWildcard.NsAny.Equals(a.nsMode))
        {
            ret.nsMode = b.nsMode;
            ret.namespaces = b.namespaces;
            ret.targetNS = b.targetNS;
        }
        else
            if (XsdWildcard.NsAny.Equals(b.nsMode))
            {
                ret.nsMode = a.nsMode;
                ret.namespaces = a.namespaces;
            }
            else
                if (XsdWildcard.NsOther.Equals(a.nsMode) && XsdWildcard.NsOther.Equals(b.nsMode))
                {
                    ret.nsMode = XsdWildcard.NsOther;
                    if (!a.targetNS.Equals(b.targetNS))
                    {
                        // Two different negations: under 1.1 the union of the excluded
                        // namespaces. Under 1.0 (Errata E1-10) ##other always excludes
                        // absent, so the negation of absent yields the other operand;
                        // two negated namespace names are not expressible
                        if (!xsd11)
                        {
                            if (a.targetNS.Length == 0)
                                ret.targetNS = b.targetNS;
                            else
                                if (b.targetNS.Length != 0)
                                    throw XsdCompiler.Invalid("src-ct.4", "the intersection of the ##other wildcards of " +
                                        XsdLexHelper.Quote(a.targetNS) +
                                        " and " +
                                        XsdLexHelper.Quote(b.targetNS) +
                                        " is not expressible");
                        }
                        else
                            ret.notNS.Add(b.targetNS);
                    }
                }
                else
                    if (XsdWildcard.NsOther.Equals(a.nsMode))
                    {
                        ret.nsMode = XsdWildcard.NsList;
                        ret.namespaces = ExcludeNS(b.namespaces, a.targetNS);
                    }
                    else
                        if (XsdWildcard.NsOther.Equals(b.nsMode))
                        {
                            ret.nsMode = XsdWildcard.NsList;
                            ret.namespaces = ExcludeNS(a.namespaces, b.targetNS);
                        }
                        else
                        {
                            ret.nsMode = XsdWildcard.NsList;
                            ret.namespaces = new();
                            foreach (var ns in a.namespaces)
                                if (b.namespaces.Contains(ns))
                                    ret.namespaces.Add(ns);
                        }
        return ret;
    }

    /// <summary>
    /// Compile the XPath of an assertion or a type alternative. A static error is a schema error. The
    /// static base URI is the [base URI] of the host element (XSD 1.1 Part 1, 3.13.2 {base URI}).
    /// </summary>
    private CompiledXPath CompileTest(string test, string? baseUri, OrderedDictionary<string, string> ns, string defaultNS, bool valueVar, string what)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        StaticContext sc = new StaticContext();
        foreach (var entry in ns)
            if (entry.Key.Length != 0)
                sc.DeclareNamespace(entry.Key, entry.Value);
        sc.SetDefaultElementNamespace(defaultNS);
        sc.SetXsdVersion(this.c.version);
        sc.SetBaseUri(baseUri);
        if (valueVar)
            sc.DeclareVariable(XsdAssertions.VarValue);
        try
        {
            return XPathCompiler.Compile(test, sc);
        }
        catch (XPathException ex)
        {
            throw XsdCompiler.Invalid("", "invalid XPath in " + what + ": " + ex.Message);
        }
    }

    /// <summary>
    /// go-xslt <code>parseAssert</code>: an XSD 1.1 xs:assert or xs:assertion (XSD 1.1 Part 1,
    /// 3.13.2). Records the <code>test</code> (empty if absent), the in-scope namespaces, the resolved
    /// XPath default namespace and the messages, and compiles the test with <code>$value</code>
    /// declared.
    /// </summary>
    internal XsdAssertion ParseAssert(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdAssertion ret = new XsdAssertion();
        ret.test = XsdNodes.AttrOrEmpty(node, "test");
        ret.ns = XsdNodes.InScopeNamespaces(node);
        ret.defaultNS = this.c.identity.ResolveXPathDefaultNamespace(node);
        ret.msgs = XsdMessages.MessagesOf(node);
        ret.xPath = CompileTest(ret.test, FnAccessor.GetBaseUri(node), ret.ns, ret.defaultNS, true, "@test");
        return ret;
    }

    /// <summary>
    /// go-xslt <code>parseAsserts</code>: the xs:assert children of a complex type body, extension or
    /// restriction, in document order. If there is at least one, the schema is marked as having
    /// assertions.
    /// </summary>
    internal List<XsdAssertion> ParseAsserts(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdAssertion> ret = new();
        foreach (var child in XsdNodes.Children(node))
            if (XsdNodes.IsXS(child, "assert"))
                ret.Add(ParseAssert(child));
        if (ret.Count != 0)
            this.c.schema!.hasAsserts = true;
        return ret;
    }

    /// <summary>
    /// go-xslt <code>parseAlternatives</code>: the xs:alternative children of an element declaration
    /// (XSD 1.1 conditional type assignment, XSD 1.1 Part 1, 3.12.2), in document order. Only the last
    /// alternative may omit <code>test</code>; a present test is compiled without <code>$value</code>.
    /// The type is the <code>type</code> attribute, else an inline xs:complexType, else an inline
    /// xs:simpleType; an alternative with none of them keeps no type.
    /// </summary>
    internal List<XsdTypeAlternative> ParseAlternatives(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdTypeAlternative> ret = new();
        IXdmNode? last = null;
        foreach (var child in XsdNodes.Children(node))
            if (XsdNodes.IsXS(child, "alternative"))
                last = child;
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXS(child, "alternative"))
                continue;
            string? test = XsdNodes.Attr(child, "test");
            // Only the last alternative (the default) may omit @test (3.3.3)
            if (test == null && child != last)
                throw XsdCompiler.Invalid("", "only the last xs:alternative may omit @test");
            XsdTypeAlternative alt = new XsdTypeAlternative();
            alt.ns = XsdNodes.InScopeNamespaces(child);
            alt.defaultNS = this.c.identity.ResolveXPathDefaultNamespace(child);
            if (test != null)
            {
                alt.xPath = CompileTest(test, FnAccessor.GetBaseUri(child), alt.ns, alt.defaultNS, false, "xs:alternative/@test");
                alt.rawTest = test;
            }
            string? typeRef = XsdNodes.Attr(child, "type");
            if (typeRef != null)
                alt.type = this.c.ResolveType(child, typeRef);
            else
            {
                IXdmNode? inlineCT = XsdNodes.FirstXSChild(child, "complexType");
                if (inlineCT != null)
                {
                    XsdComplexType ct = new XsdComplexType();
                    ParseComplexTypeInto(ct, inlineCT);
                    alt.type = ct;
                }
                else
                {
                    IXdmNode? inlineST = XsdNodes.FirstXSChild(child, "simpleType");
                    if (inlineST != null)
                    {
                        XsdSimpleType st = new XsdSimpleType();
                        this.c.simpleTypes.ParseSimpleTypeInto(st, inlineST);
                        alt.type = st;
                    }
                }
            }
            ret.Add(alt);
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>parseWildcard</code>: an xs:any or xs:anyAttribute (XSD 1.1 Part 1, 3.10.2.2).
    /// processContents defaults to strict and is taken verbatim otherwise. <code>namespace</code>:
    /// absent or <code>##any</code> admits any namespace, <code>##other</code> any other than the
    /// target namespace and absent, an empty value nothing, and a list the named namespaces with
    /// <code>##targetNamespace</code> and <code>##local</code> resolved. <code>notNamespace</code>
    /// (1.1) adds excluded namespaces the same way and must not be empty or combined with
    /// <code>namespace</code>. <code>notQName</code> (1.1) adds excluded names: <code>##defined</code>
    /// excludes every global element (or attribute) declaration known at this point,
    /// <code>##definedSibling</code> (not on xs:anyAttribute) sets the sibling flag, and a QName must
    /// use a declared prefix and lie in a namespace the wildcard admits.
    /// </summary>
    internal XsdWildcard ParseWildcard(IXdmNode node)
    {
        XsdWildcard wc = new XsdWildcard();
        wc.targetNS = this.c.tns;
        wc.process = XsdWildcard.ProcessStrict;
        string? process = XsdNodes.Attr(node, "processContents");
        if (process != null)
            wc.process = process;
        string? nsc = XsdNodes.Attr(node, "namespace");
        string? notNS = XsdNodes.Attr(node, "notNamespace");
        string local = XsdNodes.LocalName(node);
        if (nsc != null && notNS != null)
            throw XsdCompiler.Invalid("", "xs:" + local + " must not carry both namespace and notNamespace");
        if (nsc != null && nsc.Length == 0)
        {
            // An explicit empty list admits nothing
            wc.nsMode = XsdWildcard.NsList;
        }
        else
            if (nsc == null || "##any".Equals(nsc))
                wc.nsMode = XsdWildcard.NsAny;
            else
                if ("##other".Equals(nsc))
                    wc.nsMode = XsdWildcard.NsOther;
                else
                {
                    wc.nsMode = XsdWildcard.NsList;
                    foreach (var token in XsdLexHelper.XmlFields(nsc))
                    {
                        if ("##targetNamespace".Equals(token))
                            wc.namespaces.Add(this.c.tns);
                        else
                            if ("##local".Equals(token))
                                wc.namespaces.Add("");
                            else
                                if (token.StartsWith("##", StringComparison.Ordinal))
                                    throw XsdCompiler.Invalid("", "invalid wildcard namespace token " + XsdLexHelper.Quote(token));
                                else
                                    wc.namespaces.Add(token);
                    }
                }
        if (notNS != null)
        {
            // XSD 1.1 @notNamespace: everything except these namespaces
            List<string> tokens = XsdLexHelper.XmlFields(notNS);
            if (tokens.Count == 0)
                throw XsdCompiler.Invalid("", "notNamespace must not be empty");
            foreach (var token in tokens)
            {
                if ("##targetNamespace".Equals(token))
                    wc.notNS.Add(this.c.tns);
                else
                    if ("##local".Equals(token))
                        wc.notNS.Add("");
                    else
                        if (token.StartsWith("##", StringComparison.Ordinal))
                            throw XsdCompiler.Invalid("", "invalid notNamespace token " + XsdLexHelper.Quote(token));
                        else
                            wc.notNS.Add(token);
            }
        }
        string? notQName = XsdNodes.Attr(node, "notQName");
        if (notQName != null)
        {
            bool attrWildcard = "anyAttribute".Equals(local);
            foreach (var token in XsdLexHelper.XmlFields(notQName))
            {
                if ("##defined".Equals(token))
                {
                    // Every global declaration of the schema; pass 1 registered them all
                    wc.notDefined = true;
                    if (attrWildcard)
                        wc.notDefNames.AddRange(this.c.schema!.attributes.KeySet());
                    else
                        wc.notDefNames.AddRange(this.c.schema!.elements.KeySet());
                }
                else
                    if ("##definedSibling".Equals(token))
                    {
                        if (attrWildcard)
                            throw XsdCompiler.Invalid("", "##definedSibling is not allowed on xs:anyAttribute");
                        wc.notSibling = true;
                    }
                    else
                        if (token.StartsWith("##", StringComparison.Ordinal))
                            throw XsdCompiler.Invalid("", "invalid notQName token " + XsdLexHelper.Quote(token));
                        else
                        {
                            if (!XsdLexHelper.ValidQNameLexical(token))
                                throw XsdCompiler.Invalid("", "invalid QName in notQName " + XsdLexHelper.Quote(token));
                            int i = token.IndexOf(':');
                            if (i >= 0 && XsdNodes.LookupPrefix(node, token[0..i]) == null)
                                throw XsdCompiler.Invalid("", "undeclared prefix in notQName " + XsdLexHelper.Quote(token));
                            XsdName n = XsdNodes.ResolveQName(node, token);
                            // A name the wildcard would not admit anyway cannot be excluded
                            if (!wc.AdmitsNamespace(n.Space))
                                throw XsdCompiler.Invalid("", "notQName " +
                                    XsdLexHelper.Quote(token) +
                                    " is not in a namespace the wildcard allows");
                            wc.notNames.Add(n);
                        }
            }
        }
        return wc;
    }

    /// <summary>
    /// go-xslt <code>parseParticle</code>: one particle (model group, group reference, element or
    /// wildcard) with its occurrence bounds, one nesting level deeper. A group reference resolves like
    /// an attribute group reference: src-resolve for a namespace that is not imported, the original
    /// group for a self-reference inside xs:redefine, then the chameleon-adjusted name. An element
    /// particle keeps the element's documentation.
    /// </summary>
    internal XsdParticle ParseParticle(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        this.c.EnterNesting();
        try
        {
            int[] occurs = OccursOf(node);
            int min = occurs[0];
            int max = occurs[1];
            string local = XsdNodes.LocalName(node);
            switch (local)
            {
                case "sequence":
                case "choice":
                case "all":
                    return new XsdParticle(min, max, ParseModelGroup(node));
                case "group":
                {
                    string? @ref = XsdNodes.Attr(node, "ref");
                    if (@ref == null)
                        throw XsdCompiler.Invalid("", "group without a ref");
                    XsdName groupName = XsdNodes.ResolveQName(node, @ref);
                    XsdModelGroup? group = this.c.groups.Get(groupName);
                    if (group != null && !this.c.ReachableNS(groupName.Space))
                        throw XsdCompiler.Invalid("src-resolve", "group " + groupName + " is in a namespace this schema does not import");
                    XsdModelGroup? orig = this.c.redefineGroup.GetValueOrDefault(groupName);
                    if (orig != null && XsdCompiler.WithinRedefine(node))
                    {
                        // Reference to a redefined group from inside the redefine
                        group = orig;
                    }
                    if (group == null)
                        throw XsdCompiler.Invalid("", "unresolved group ref " + @ref);
                    XsdParticle ret = new XsdParticle(min, max, group);
                    ret.groupRef = true;
                    return ret;
                }
                case "element":
                {
                    XsdElementDecl decl = ParseLocalElement(node);
                    XsdParticle ret = new XsdParticle(min, max, decl);
                    List<XsdDocumentation> docs = this.c.DocsOf(node);
                    if (docs.Count != 0)
                        ret.docs = docs;
                    return ret;
                }
                case "any":
                    return new XsdParticle(min, max, ParseWildcard(node));
                default:
                    throw XsdCompiler.Invalid("", "unexpected particle xs:" + local);
            }
        }
        finally
        {
            this.c.LeaveNesting();
        }
    }

    /// <summary>
    /// go-xslt <code>parseComplexTypeInto</code>: fill a complex type from an xs:complexType element
    /// (XSD 1.1 Part 1, 3.4.2), one nesting level deeper. The type is registered for the whole-schema
    /// checks; abstract, <code>final</code> and <code>block</code> are read, the latter two falling
    /// back to finalDefault and blockDefault. xs:simpleContent and xs:complexContent are delegated;
    /// otherwise the shorthand form (an implicit restriction of xs:anyType) takes the direct model
    /// group, attributes and assertions, and the kind is mixed, element-only or empty (no particle),
    /// followed by the open content. The defaultAttributes group is merged in all three forms.
    /// </summary>
    internal void ParseComplexTypeInto(XsdComplexType ct, IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        this.c.EnterNesting();
        try
        {
            // Named and anonymous alike, for the whole-schema checks
            this.c.allCTs.Add(ct);
            ct.docs = this.c.DocsOf(node);
            ct.@abstract = XsdNodes.AttrIs(node, "abstract", "true");
            string? final = XsdNodes.Attr(node, "final");
            if (final != null)
                ct.final = XsdDerivation.ParseBlockSet(final);
            else
                if (this.c.finalDefault.Length != 0)
                    ct.final = XsdDerivation.ParseBlockSet(this.c.finalDefault);
            string? block = XsdNodes.Attr(node, "block");
            if (block != null)
                ct.block = XsdDerivation.ParseBlockSet(block);
            else
                if (this.c.blockDefault.Length != 0)
                    ct.block = XsdDerivation.ParseBlockSet(this.c.blockDefault);
            bool mixed = XsdNodes.BoolAttrTrue(node, "mixed");
            IXdmNode? sc = XsdNodes.FirstXSChild(node, "simpleContent");
            if (sc != null)
            {
                ParseSimpleContent(ct, sc);
                ApplyDefaultAttrs(ct, node);
                return;
            }
            IXdmNode? cc = XsdNodes.FirstXSChild(node, "complexContent");
            if (cc != null)
            {
                ParseComplexContent(ct, cc, mixed);
                ApplyDefaultAttrs(ct, node);
                return;
            }
            // Shorthand: a direct model group plus attributes, an implicit
            // restriction of xs:anyType
            XsdParticle? particle = ParseContentModel(node);
            ct.particle = particle!;
            XsdComponentChecks.CheckElementConsistency(particle);
            XsdEffectiveAttributes attrs = ParseAttributes(node);
            ct.attrUses = attrs.Uses;
            ct.attrWildcard = attrs.Wildcard!;
            ct.asserts = ParseAsserts(node);
            if (mixed)
                ct.kind = XsdContentKind.Mixed;
            else
                ct.kind = particle != null ? XsdContentKind.ElementOnly : XsdContentKind.Empty;
            ApplyOpenContent(ct, node);
            ApplyDefaultAttrs(ct, node);
        }
        finally
        {
            this.c.LeaveNesting();
        }
    }

    /// <summary>
    /// go-xslt <code>parseGroupBody</code>: the model group of a named group definition, from its
    /// first xs:sequence, xs:choice or xs:all child.
    /// </summary>
    internal XsdModelGroup ParseGroupBody(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var child in XsdNodes.Children(node))
            if (XsdNodes.IsXS(child, "sequence") || XsdNodes.IsXS(child, "choice") || XsdNodes.IsXS(child, "all"))
                return ParseModelGroup(child);
        throw XsdCompiler.Invalid("", "group without a model group");
    }

    /// <summary>
    /// go-xslt <code>parseAttrGroupBody</code>: the uses and wildcard of an attribute group.
    /// Prohibited uses contribute nothing through a group reference (attZ015).
    /// </summary>
    internal XsdAttributeGroup ParseAttrGroupBody(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdEffectiveAttributes attrs = ParseAttributes(node);
        List<XsdAttributeUse> kept = new();
        foreach (var use in attrs.Uses)
            if (!use.prohibited)
                kept.Add(use);
        return new XsdAttributeGroup(kept, attrs.Wildcard);
    }
}
