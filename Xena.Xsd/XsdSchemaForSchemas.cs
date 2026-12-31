// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Ops;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Structural validation of schema documents against the schema for schemas
/// (go-xslt <code>schemavalid.go</code>, and <code>validateAttrValues</code> /
/// <code>validBlockFinal</code> of <code>structure.go</code>): the attributes
/// each XSD element admits and their fixed vocabularies, the permitted child
/// elements and their order, occurrence values, and the syntactic Schema
/// Representation Constraints that need no component. The allowed attribute
/// sets are the union of XSD 1.0 and 1.1; foreign-namespace attributes are
/// always allowed. Both walks are iterative.
/// </summary>
sealed class XsdSchemaForSchemas
{
    /// <summary>The legal values of the fixed-vocabulary attributes.</summary>
    /// <summary>
    /// The code of a misplaced or repeated child element, as Xerces names the
    /// schema-for-schemas content model violation
    /// </summary>
    private const string ErrElementContent = "s4s-elt-invalid-content.1";
    private static Dictionary<string, HashSet<string>> EnumAttrValues = new();
    /// <summary>The boolean-valued attributes.</summary>
    private static readonly HashSet<string> BoolAttrs = new("abstract", "nillable", "mixed", "inheritable");
    /// <summary>The allowed unqualified attributes per XSD element (id everywhere).</summary>
    private static Dictionary<string, HashSet<string>> AllowedAttrs = new();
    /// <summary>XSD 1.1 constructs; their appearance in a 1.0 schema is an error.</summary>
    private static readonly HashSet<string> Xsd11OnlyElements = new("openContent", "defaultOpenContent", "assert", "alternative", "override");
    /// <summary>
    /// The attributes XSD 1.1 added, by element; in a 1.0 schema they are an
    /// error. notNamespace and notQName are not among them: the W3C suite runs
    /// its cases of both (s3_10_*) under 1.0 as well and wants them obeyed.
    /// </summary>
    private static Dictionary<string, HashSet<string>> Xsd11OnlyAttrs = new();
    /// <summary>The attributes of a schema document whose value is a QName or a list of them.</summary>
    private static readonly HashSet<string> QnameAttrs = new("type", "ref", "base", "refer", "itemType", "memberTypes", "substitutionGroup", "defaultAttributes", "notQName");
    /// <summary>
    /// The permitted child elements of XSD elements with an unambiguous content
    /// model (annotation added everywhere except where noted); elements absent
    /// here are not child-checked.
    /// </summary>
    private static Dictionary<string, HashSet<string>> AllowedChildren = new();
    /// <summary>The constraining facets plus annotation and simpleType.</summary>
    private static readonly HashSet<string> FacetChildren = Cset("simpleType", "minExclusive", "minInclusive", "maxExclusive", "maxInclusive", "totalDigits", "fractionDigits", "length", "minLength", "maxLength", "enumeration", "whiteSpace", "pattern", "assertion", "explicitTimezone");
    /// <summary>Per parent element, the allowed children of a restriction/extension below it.</summary>
    private static Dictionary<string, Dictionary<string, HashSet<string>>> DerivChildrenByParent = new();
    /// <summary>The XSD elements whose @name must be an NCName.</summary>
    private static readonly HashSet<string> NcnameElems = new("element", "attribute", "simpleType", "complexType", "group", "attributeGroup", "notation", "key", "keyref", "unique");

    static XsdSchemaForSchemas()
    {
        Xsd11OnlyAttrs.Put("schema", new("defaultAttributes", "xpathDefaultNamespace"));
        Xsd11OnlyAttrs.Put("element", new("targetNamespace"));
        Xsd11OnlyAttrs.Put("attribute", new("targetNamespace", "inheritable"));
        Xsd11OnlyAttrs.Put("complexType", new("defaultAttributesApply"));
        Xsd11OnlyAttrs.Put("key", new("ref"));
        Xsd11OnlyAttrs.Put("keyref", new("ref"));
        Xsd11OnlyAttrs.Put("unique", new("ref"));
        Xsd11OnlyAttrs.Put("selector", new("xpathDefaultNamespace"));
        Xsd11OnlyAttrs.Put("field", new("xpathDefaultNamespace"));

        EnumAttrValues.Put("form", new("qualified", "unqualified"));
        EnumAttrValues.Put("elementFormDefault", new("qualified", "unqualified"));
        EnumAttrValues.Put("attributeFormDefault", new("qualified", "unqualified"));
        EnumAttrValues.Put("use", new("optional", "required", "prohibited"));
        EnumAttrValues.Put("processContents", new("strict", "lax", "skip"));

        AllowedAttrs.Put("schema", Set("targetNamespace", "version", "elementFormDefault", "attributeFormDefault", "blockDefault", "finalDefault", "defaultAttributes", "xpathDefaultNamespace", "lang"));
        AllowedAttrs.Put("element", Set("name", "ref", "type", "minOccurs", "maxOccurs", "default", "fixed", "nillable", "abstract", "substitutionGroup", "block", "final", "form", "targetNamespace"));
        AllowedAttrs.Put("attribute", Set("name", "ref", "type", "use", "default", "fixed", "form", "targetNamespace", "inheritable"));
        AllowedAttrs.Put("complexType", Set("name", "abstract", "mixed", "block", "final", "defaultAttributesApply"));
        AllowedAttrs.Put("simpleType", Set("name", "final"));
        AllowedAttrs.Put("complexContent", Set("mixed"));
        AllowedAttrs.Put("simpleContent", Set());
        AllowedAttrs.Put("restriction", Set("base"));
        AllowedAttrs.Put("extension", Set("base"));
        AllowedAttrs.Put("sequence", Set("minOccurs", "maxOccurs"));
        AllowedAttrs.Put("choice", Set("minOccurs", "maxOccurs"));
        AllowedAttrs.Put("all", Set("minOccurs", "maxOccurs"));
        AllowedAttrs.Put("group", Set("name", "ref", "minOccurs", "maxOccurs"));
        AllowedAttrs.Put("attributeGroup", Set("name", "ref"));
        AllowedAttrs.Put("any", Set("namespace", "processContents", "minOccurs", "maxOccurs", "notNamespace", "notQName"));
        AllowedAttrs.Put("anyAttribute", Set("namespace", "processContents", "notNamespace", "notQName"));
        AllowedAttrs.Put("key", Set("name", "ref"));
        AllowedAttrs.Put("keyref", Set("name", "ref", "refer"));
        AllowedAttrs.Put("unique", Set("name", "ref"));
        AllowedAttrs.Put("selector", Set("xpath", "xpathDefaultNamespace"));
        AllowedAttrs.Put("field", Set("xpath", "xpathDefaultNamespace"));
        AllowedAttrs.Put("annotation", Set());
        AllowedAttrs.Put("appinfo", Set("source"));
        AllowedAttrs.Put("documentation", Set("source", "lang"));
        AllowedAttrs.Put("notation", Set("name", "public", "system"));
        AllowedAttrs.Put("import", Set("namespace", "schemaLocation"));
        AllowedAttrs.Put("include", Set("schemaLocation"));
        AllowedAttrs.Put("redefine", Set("schemaLocation"));
        AllowedAttrs.Put("override", Set("schemaLocation"));
        AllowedAttrs.Put("list", Set("itemType"));
        AllowedAttrs.Put("union", Set("memberTypes"));
        AllowedAttrs.Put("enumeration", Set("value"));
        AllowedAttrs.Put("pattern", Set("value"));
        foreach (var facet in new string[] { "whiteSpace", "length", "minLength", "maxLength", "minInclusive", "maxInclusive", "minExclusive", "maxExclusive", "totalDigits", "fractionDigits", "explicitTimezone" })
            AllowedAttrs.Put(facet, Set("value", "fixed"));
        AllowedAttrs.Put("assert", Set("test", "xpathDefaultNamespace"));
        AllowedAttrs.Put("assertion", Set("test", "xpathDefaultNamespace"));
        AllowedAttrs.Put("alternative", Set("test", "type", "xpathDefaultNamespace"));
        AllowedAttrs.Put("openContent", Set("mode"));
        AllowedAttrs.Put("defaultOpenContent", Set("mode", "appliesToEmpty"));

        AllowedChildren.Put("redefine", Cset("simpleType", "complexType", "group", "attributeGroup"));
        // Structures 1.1 section 4.2.5: xs:override holds the named component
        // declarations of xs:schema, nothing else
        AllowedChildren.Put("override", Cset("simpleType", "complexType", "group", "attributeGroup", "element", "attribute", "notation"));
        AllowedChildren.Put("element", Cset("simpleType", "complexType", "key", "keyref", "unique", "alternative"));
        AllowedChildren.Put("attribute", Cset("simpleType"));
        AllowedChildren.Put("simpleType", Cset("restriction", "list", "union"));
        AllowedChildren.Put("complexType", Cset("simpleContent", "complexContent", "group", "sequence", "choice", "all", "attribute", "attributeGroup", "anyAttribute", "assert", "openContent"));
        AllowedChildren.Put("complexContent", Cset("restriction", "extension"));
        AllowedChildren.Put("simpleContent", Cset("restriction", "extension"));
        AllowedChildren.Put("sequence", Cset("element", "group", "sequence", "choice", "any"));
        AllowedChildren.Put("choice", Cset("element", "group", "sequence", "choice", "any"));
        AllowedChildren.Put("all", Cset("element", "group", "any"));
        AllowedChildren.Put("group", Cset("sequence", "choice", "all"));
        AllowedChildren.Put("attributeGroup", Cset("attribute", "attributeGroup", "anyAttribute"));
        AllowedChildren.Put("key", Cset("selector", "field"));
        AllowedChildren.Put("keyref", Cset("selector", "field"));
        AllowedChildren.Put("unique", Cset("selector", "field"));
        AllowedChildren.Put("list", Cset("simpleType"));
        AllowedChildren.Put("union", Cset("simpleType"));
        AllowedChildren.Put("selector", Cset());
        AllowedChildren.Put("field", Cset());
        AllowedChildren.Put("any", Cset());
        AllowedChildren.Put("anyAttribute", Cset());
        AllowedChildren.Put("openContent", Cset("any"));
        AllowedChildren.Put("defaultOpenContent", Cset("any"));
        AllowedChildren.Put("notation", Cset());
        // xs:annotation holds only appinfo/documentation, never another annotation
        AllowedChildren.Put("annotation", new("appinfo", "documentation"));
        AllowedChildren.Put("include", Cset());
        AllowedChildren.Put("import", Cset());
        AllowedChildren.Put("schema", Cset("include", "import", "redefine", "override", "element", "attribute", "notation", "simpleType", "complexType", "group", "attributeGroup", "defaultOpenContent"));
        foreach (var facet in new string[] { "enumeration", "pattern", "whiteSpace", "length", "minLength", "maxLength", "minInclusive", "maxInclusive", "minExclusive", "maxExclusive", "totalDigits", "fractionDigits" })
            AllowedChildren.Put(facet, Cset());

        Dictionary<string, HashSet<string>> simpleType = new();
        simpleType.Put("restriction", FacetChildren);
        DerivChildrenByParent.Put("simpleType", simpleType);
        Dictionary<string, HashSet<string>> simpleContent = new();
        HashSet<string> sCRestriction = new(FacetChildren);
        sCRestriction.AddAll(Cset("attribute", "attributeGroup", "anyAttribute", "assert"));
        simpleContent.Put("restriction", sCRestriction);
        simpleContent.Put("extension", Cset("attribute", "attributeGroup", "anyAttribute", "assert"));
        DerivChildrenByParent.Put("simpleContent", simpleContent);
        Dictionary<string, HashSet<string>> complexContent = new();
        HashSet<string> cc = Cset("group", "sequence", "choice", "all", "attribute", "attributeGroup", "anyAttribute", "assert", "openContent");
        complexContent.Put("restriction", cc);
        complexContent.Put("extension", cc);
        DerivChildrenByParent.Put("complexContent", complexContent);
    }

    private static readonly XsdSchemaForSchemas Instance = new XsdSchemaForSchemas();

    private XsdSchemaForSchemas()
    {}


    private static HashSet<string> Set(params string[] names)
    {
        HashSet<string> ret = new(names);
        ret.Add("id");
        return ret;
    }


    private static HashSet<string> Cset(params string[] names)
    {
        HashSet<string> ret = new(names);
        ret.Add("annotation");
        return ret;
    }


    private static HashSet<string> BlockFinalSet(params string[] names)
    {
        return new(names);
    }

    /// <summary>
    /// go-xslt <code>validBlockFinal</code>: <code>#all</code>, or a list of the
    /// derivation-control keywords allowed for that element and attribute.
    /// </summary>
    private static bool ValidBlockFinal(string elem, string attr, string v, XsdVersion version)
    {
        if ("#all".Equals(v))
            return true;
        HashSet<string> allowed;
        switch (elem)
        {
            case "element":
                allowed = "block".Equals(attr) ? BlockFinalSet("extension", "restriction", "substitution")
                                                                                  : BlockFinalSet("extension", "restriction");
                break;
            case "complexType":
                allowed = BlockFinalSet("extension", "restriction");
                break;
            case "simpleType":
                // XSD 1.1 widened simpleDerivationSet by extension (bug 2074)
                allowed = version == XsdVersion.V10 ? BlockFinalSet("restriction", "list", "union")
                                                                                              : BlockFinalSet("restriction", "list", "union", "extension");
                break;
            case "schema":
                allowed = "blockDefault".Equals(attr) ? BlockFinalSet("extension", "restriction", "substitution")
                                                                                                  : BlockFinalSet("extension", "restriction", "list", "union");
                break;
            default:
                allowed = BlockFinalSet("extension", "restriction", "substitution", "list", "union");
                break;
        }
        foreach (var token in XsdLexHelper.XmlFields(v))
            if (!allowed.Contains(token))
                return false;
        return true;
    }

    /// <summary>
    /// The attribute value checks of one schema element. An attribute in the XSD
    /// namespace is rejected outright; attributes in any other namespace are
    /// ignored. Of the unqualified attributes, after whitespace collapsing:
    /// <code>id</code> must be an NCName not used before in the document, the
    /// boolean attributes must be <code>true</code>, <code>false</code>,
    /// <code>1</code> or <code>0</code>, <code>block</code>, <code>final</code>,
    /// <code>blockDefault</code> and <code>finalDefault</code> must pass
    /// ._validBlockFinal, and an attribute with an enumerated value set
    /// must take one of its values. Other attributes are not checked here.
    /// </summary>
    private static void CheckAttrValues(IXdmNode element, HashSet<string> seenIDs, XsdVersion version)
    {
        string elem = XsdNodes.LocalName(element);
        foreach (var a in XsdNodes.Attributes(element))
        {
            string ns = XsdNodes.NamespaceUri(a);
            string local = XsdNodes.LocalName(a);
            if (XsdConstants.NsXs.Equals(ns))
            {
                // An attribute in the XSD namespace is never legal on a schema element
                throw XsdCompiler.Invalid("", "attribute {xsd}" + local + " is not allowed on xs:" + elem);
            }
            if (!ns.IsEmpty)
                continue;
            string v = XsdWhiteSpace.CollapseText(a.Value);
            if ("id".Equals(local))
            {
                if (!XsdLexHelper.IsNCName(v))
                    throw XsdCompiler.Invalid("", "invalid id value " + XsdLexHelper.Quote(a.Value));
                if (!seenIDs.Add(v))
                    throw XsdCompiler.Invalid("", "duplicate id " + XsdLexHelper.Quote(v));
            }
            else
                if (BoolAttrs.Contains(local))
                {
                    if (!"true".Equals(v) && !"false".Equals(v) && !"1".Equals(v) && !"0".Equals(v))
                        throw XsdCompiler.Invalid("", "invalid boolean value " + XsdLexHelper.Quote(a.Value) + " for @" + local);
                }
                else
                    if ("block".Equals(local) ||
                    "final".Equals(local) ||
                    "blockDefault".Equals(local) ||
                    "finalDefault".Equals(local))
                    {
                        if (!ValidBlockFinal(elem, local, v, version))
                            throw XsdCompiler.Invalid("", "invalid value " + XsdLexHelper.Quote(a.Value) + " for @" + local);
                    }
                    else
                    {
                        HashSet<string> allowed = EnumAttrValues.Get(local);
                        if (allowed != null && !allowed.Contains(v))
                            throw XsdCompiler.Invalid("", "invalid value " + XsdLexHelper.Quote(a.Value) + " for @" + local);
                    }
        }
    }

    /// <summary>go-xslt <code>occursValue</code>: a nonNegativeInteger, large values saturate.</summary>
    private static long OccursValue(string s)
    {
        if (s.IsEmpty)
            return -1;
        int i = s[0] == '+' ? 1 : 0;
        if (i >= s.Length)
            return -1;
        long n = 0;
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9')
                return -1;
            if (n < 1L << 60)
                n = n * 10 + (c - '0');
        }
        return Math.Min(n, 1L << 60);
    }

    /// <summary>
    /// go-xslt <code>checkOccurs</code>: minOccurs a nonNegativeInteger,
    /// maxOccurs one or <code>unbounded</code>, minOccurs not above maxOccurs.
    /// </summary>
    private static void CheckOccurs(IXdmNode element)
    {
        long minCount = 1;
        long maxCount = 1;
        string minText = XsdNodes.Attr(element, "minOccurs");
        if (minText != null)
        {
            minCount = OccursValue(XsdWhiteSpace.CollapseText(minText));
            if (minCount < 0)
                throw XsdCompiler.Invalid("", "invalid minOccurs " + XsdLexHelper.Quote(minText));
        }
        string maxText = XsdNodes.Attr(element, "maxOccurs");
        if (maxText != null)
        {
            string cv = XsdWhiteSpace.CollapseText(maxText);
            if ("unbounded".Equals(cv))
                maxCount = 1L << 62;
            else
            {
                maxCount = OccursValue(cv);
                if (maxCount < 0)
                    throw XsdCompiler.Invalid("", "invalid maxOccurs " + XsdLexHelper.Quote(maxText));
            }
        }
        if (minCount > maxCount)
            throw XsdCompiler.Invalid("", "minOccurs (" + minCount + ") exceeds maxOccurs");
    }

    private static bool HasXSChild(IXdmNode element, string local)
    {
        return XsdNodes.FirstXSChild(element, local) != null;
    }

    /// <summary>The S4S consistency of an (default) open content element.</summary>
    private static void CheckOpenContentElement(IXdmNode el, string elem)
    {
        string mode = "interleave";
        string modeAttr = XsdNodes.Attr(el, "mode");
        if (modeAttr != null)
            mode = XsdWhiteSpace.CollapseText(modeAttr);
        if (!"none".Equals(mode) && !"interleave".Equals(mode) && !"suffix".Equals(mode))
            throw XsdCompiler.Invalid("", "invalid xs:" + elem + " mode " + XsdLexHelper.Quote(mode));
        if ("defaultOpenContent".Equals(elem) && "none".Equals(mode))
            throw XsdCompiler.Invalid("", "xs:defaultOpenContent mode may not be \"none\"");
        bool hasAny = HasXSChild(el, "any");
        if ("none".Equals(mode) && hasAny)
            throw XsdCompiler.Invalid("", "xs:openContent with mode=\"none\" must not have an xs:any child");
        if (!"none".Equals(mode) && !hasAny)
            throw XsdCompiler.Invalid("", "xs:" + elem + " with mode=" + XsdLexHelper.Quote(mode) + " requires an xs:any child");
        // Inside a complexContent restriction an openContent needs a particle
        // sibling to attach to
        IXdmNode parent = el.Parent;
        if ("openContent".Equals(elem) && XsdNodes.IsXS(parent, "restriction"))
        {
            bool hasParticle = false;
            foreach (var sib in XsdNodes.Children(parent))
                if (XsdNodes.IsXS(sib, "group") ||
                    XsdNodes.IsXS(sib, "sequence") ||
                    XsdNodes.IsXS(sib, "choice") ||
                    XsdNodes.IsXS(sib, "all"))
                {
                    hasParticle = true;
                    break;
                }
            if (!hasParticle)
                throw XsdCompiler.Invalid("", "xs:openContent in a restriction requires a sibling particle");
        }
        // The open-content xs:any is not a particle: no occurrence attributes
        foreach (var child in XsdNodes.Children(el))
        {
            if (!XsdNodes.IsXS(child, "any"))
                continue;
            if (XsdNodes.HasAttr(child, "minOccurs"))
                throw XsdCompiler.Invalid("", "minOccurs is not allowed on an open-content xs:any");
            if (XsdNodes.HasAttr(child, "maxOccurs"))
                throw XsdCompiler.Invalid("", "maxOccurs is not allowed on an open-content xs:any");
        }
    }

    /// <summary>
    /// The children of xs:schema/redefine/override: a global definition is no
    /// reference and has no local-only attributes; xs:defaultOpenContent precedes
    /// every component declaration.
    /// </summary>
    private static void CheckTopLevelChildren(IXdmNode el)
    {
        bool seenComponent = false;
        foreach (var child in XsdNodes.Children(el))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string local = XsdNodes.LocalName(child);
            switch (local)
            {
                case "element":
                case "attribute":
                case "notation":
                case "simpleType":
                case "complexType":
                case "group":
                case "attributeGroup":
                    seenComponent = true;
                    break;
                case "defaultOpenContent":
                    if (seenComponent)
                        throw XsdCompiler.Invalid("", "xs:defaultOpenContent must precede the schema's component declarations");
                    break;
                default:
                    break;
            }
            switch (local)
            {
                case "element":
                case "attribute":
                case "group":
                case "attributeGroup":
                    if (XsdNodes.HasAttr(child, "ref"))
                        throw XsdCompiler.Invalid("", "a top-level xs:" + local + " must be a definition, not a ref");
                    if (XsdNodes.HasAttr(child, "minOccurs"))
                        throw XsdCompiler.Invalid("", "minOccurs is not allowed on a top-level xs:" + local);
                    if (XsdNodes.HasAttr(child, "maxOccurs"))
                        throw XsdCompiler.Invalid("", "maxOccurs is not allowed on a top-level xs:" + local);
                    if (("element".Equals(local) || "attribute".Equals(local)) && XsdNodes.HasAttr(child, "form"))
                        throw XsdCompiler.Invalid("", "form is not allowed on a top-level xs:" + local);
                    if ("attribute".Equals(local) && XsdNodes.HasAttr(child, "use"))
                        throw XsdCompiler.Invalid("", "use is not allowed on a top-level attribute");
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkDeclConstraints</code>: the syntactic Schema
    /// Representation Constraints of one XSD element that are independent of the
    /// wider schema.
    /// </summary>
    private static void CheckDeclConstraints(IXdmNode el, XsdVersion version)
    {
        string elem = XsdNodes.LocalName(el);
        // An identity constraint is annotation? selector field+ (and a refer on
        // keyref); a name is required unless this is the 1.1 @ref form
        if ("key".Equals(elem) || "keyref".Equals(elem) || "unique".Equals(elem))
        {
            int sel = 0;
            int field = 0;
            bool sawSel = false;
            foreach (var child in XsdNodes.Children(el))
            {
                if (!XsdNodes.IsXSElement(child))
                    continue;
                switch (XsdNodes.LocalName(child))
                {
                    case "selector":
                        if (sawSel || field > 0)
                            throw XsdCompiler.Invalid("", "xs:" + elem + " must have exactly one xs:selector, before its fields");
                        sawSel = true;
                        sel++;
                        break;
                    case "field":
                        if (!sawSel)
                            throw XsdCompiler.Invalid("", "xs:" + elem + ": xs:field must follow the xs:selector");
                        field++;
                        break;
                    default:
                        break;
                }
            }
            if (!XsdNodes.HasAttr(el, "ref"))
            {
                if (sel != 1 || field == 0)
                    throw XsdCompiler.Invalid("", "xs:" + elem + " requires one xs:selector followed by at least one xs:field");
                if (!XsdNodes.HasAttr(el, "name"))
                    throw XsdCompiler.Invalid("", "xs:" + elem + " requires a name");
                if ("keyref".Equals(elem) && !XsdNodes.HasAttr(el, "refer"))
                    throw XsdCompiler.Invalid("", "xs:keyref requires a refer");
            }
        }

        // A top-level declaration is named and has no occurrence or use
        bool topLevel = XsdNodes.IsTopLevelParent(el.Parent);
        switch (elem)
        {
            case "simpleType":
            case "complexType":
            case "group":
            case "attributeGroup":
            case "notation":
                if (topLevel && !XsdNodes.HasAttr(el, "name"))
                    throw XsdCompiler.Invalid("", "a top-level xs:" + elem + " requires a name");
                break;
            case "element":
            case "attribute":
                if (topLevel)
                {
                    if (!XsdNodes.HasAttr(el, "name"))
                        throw XsdCompiler.Invalid("", "a top-level xs:" + elem + " requires a name");
                    foreach (var attr in new string[] { "minOccurs", "maxOccurs", "use", "form", "ref" })
                        if (XsdNodes.HasAttr(el, attr))
                            throw XsdCompiler.Invalid("", "a top-level xs:" + elem + " must not have @" + attr);
                }
                break;
            default:
                break;
        }

        // The particle of a named model group definition has no occurrence
        if ("group".Equals(elem) && XsdNodes.HasAttr(el, "name"))
            foreach (var child in XsdNodes.Children(el))
            {
                if (!XsdNodes.IsXSElement(child))
                    continue;
                switch (XsdNodes.LocalName(child))
                {
                    case "sequence":
                    case "choice":
                    case "all":
                        if (XsdNodes.HasAttr(child, "minOccurs"))
                            throw XsdCompiler.Invalid("", "the content of a named xs:group must not have minOccurs");
                        if (XsdNodes.HasAttr(child, "maxOccurs"))
                            throw XsdCompiler.Invalid("", "the content of a named xs:group must not have maxOccurs");
                        break;
                    default:
                        break;
                }
            }

        // A reference carries no content but an annotation
        switch (elem)
        {
            case "element":
            case "attribute":
            case "group":
            case "attributeGroup":
                if (XsdNodes.HasAttr(el, "ref"))
                    foreach (var child in XsdNodes.Children(el))
                        if (XsdNodes.IsXSElement(child) && !"annotation".Equals(XsdNodes.LocalName(child)))
                            throw XsdCompiler.Invalid("", "xs:" + elem + " with a ref must not have " + XsdNodes.LocalName(child) + " children");
                break;
            default:
                break;
        }

        // At most one inline type definition
        if ("attribute".Equals(elem) || "element".Equals(elem))
        {
            int types = 0;
            foreach (var child in XsdNodes.Children(el))
                if (XsdNodes.IsXS(child, "simpleType") || XsdNodes.IsXS(child, "complexType"))
                    types++;
            if (types > 1)
                throw XsdCompiler.Invalid("", "xs:" + elem + " may have at most one inline type definition");
        }
        switch (elem)
        {
            case "complexType":
            case "restriction":
            case "extension":
            case "group":
            case "attributeGroup":
            {
                int groups = 0;
                int anyAttrs = 0;
                bool seenAttr = false;
                bool seenAnyAttr = false;
                foreach (var child in XsdNodes.Children(el))
                {
                    if (!XsdNodes.IsXSElement(child))
                        continue;
                    switch (XsdNodes.LocalName(child))
                    {
                        case "group":
                        case "all":
                        case "choice":
                        case "sequence":
                            groups++;
                            // The content model precedes the attribute declarations
                            if (seenAttr)
                                throw XsdCompiler.Invalid("", "model group must come before attributes in xs:" + elem);
                            break;
                        case "anyAttribute":
                            anyAttrs++;
                            seenAttr = true;
                            seenAnyAttr = true;
                            break;
                        case "attribute":
                        case "attributeGroup":
                            seenAttr = true;
                            // The attribute wildcard is the last of the attribute uses
                            if (seenAnyAttr)
                                throw XsdCompiler.Invalid("", "anyAttribute must be the last attribute in xs:" + elem);
                            break;
                        default:
                            break;
                    }
                }
                if (groups > 1)
                    throw XsdCompiler.Invalid("", "xs:" + elem + " has more than one model-group child");
                if (anyAttrs > 1)
                    throw XsdCompiler.Invalid("", "xs:" + elem + " has more than one anyAttribute");
                break;
            }
            default:
                break;
        }
        // Every named component's name must be an NCName
        string name = XsdNodes.Attr(el, "name");
        if (name != null && NcnameElems.Contains(elem) && !XsdLexHelper.IsNCName(XsdWhiteSpace.CollapseText(name)))
            throw XsdCompiler.Invalid("", "invalid name " + XsdLexHelper.Quote(name) + " for xs:" + elem);
        // An inline type definition must be anonymous
        IXdmNode parent = el.Parent;
        if (name != null && XsdNodes.IsXSElement(parent))
        {
            string parentText = XsdNodes.LocalName(parent);
            if (("simpleType".Equals(elem) &&
                ("restriction".Equals(parentText) || "list".Equals(parentText) || "union".Equals(parentText))) ||
                ("complexType".Equals(elem) && "element".Equals(parentText)))
                throw XsdCompiler.Invalid("", "an inline xs:" + elem + " must not have a name");
        }
        switch (elem)
        {
            case "all":
            {
                // cos-all-limited: minOccurs 0/1, maxOccurs 1 (1.1 also 0), and in
                // 1.0 each member maxOccurs at most 1
                string max = XsdNodes.Attr(el, "maxOccurs");
                if (max != null)
                {
                    string s = XsdWhiteSpace.CollapseText(max);
                    if (!"1".Equals(s))
                    {
                        if (!"0".Equals(s) || version == XsdVersion.V10)
                            throw XsdCompiler.Invalid("", "xs:all must have maxOccurs=1");
                    }
                }
                string min = XsdNodes.Attr(el, "minOccurs");
                if (min != null)
                {
                    string s = XsdWhiteSpace.CollapseText(min);
                    if (!"0".Equals(s) && !"1".Equals(s))
                        throw XsdCompiler.Invalid("", "xs:all minOccurs must be 0 or 1");
                }
                if (version == XsdVersion.V10)
                    foreach (var child in XsdNodes.Children(el))
                    {
                        if (!XsdNodes.IsXS(child, "element"))
                            continue;
                        string childMax = XsdNodes.Attr(child, "maxOccurs");
                        if (childMax != null)
                        {
                            string s = XsdWhiteSpace.CollapseText(childMax);
                            if (!"0".Equals(s) && !"1".Equals(s))
                                throw XsdCompiler.Invalid("", "a member of xs:all must have maxOccurs 0 or 1");
                        }
                    }
                break;
            }
            case "sequence":
            case "choice":
                // An xs:all may only be the whole content model
                foreach (var child in XsdNodes.Children(el))
                    if (XsdNodes.IsXS(child, "all"))
                        throw XsdCompiler.Invalid("", "xs:all may only appear as the top-level content model");
                break;
            case "appinfo":
            case "documentation":
                // @source is xs:anyURI: under 1.0 an RFC 2396 URI reference
                if (version == XsdVersion.V10)
                {
                    string source = XsdNodes.Attr(el, "source");
                    if (source != null && !XsdLexHelper.ValidAnyURI10(XsdWhiteSpace.CollapseText(source)))
                        throw XsdCompiler.Invalid("", "invalid anyURI " + XsdLexHelper.Quote(source) + " for @source");
                }
                break;
            case "openContent":
            case "defaultOpenContent":
                CheckOpenContentElement(el, elem);
                break;
            case "simpleType":
            case "simpleContent":
                // A simple-type restriction may not derive from the ur-types
                foreach (var child in XsdNodes.Children(el))
                {
                    if (!XsdNodes.IsXS(child, "restriction"))
                        continue;
                    string baseText = XsdNodes.Attr(child, "base");
                    if (baseText == null)
                        continue;
                    XsdName @base = XsdNodes.ResolveQName(child, baseText);
                    if (XsdComplexType.AnyTypeName.Equals(@base))
                    {
                        // simpleContent may restrict xs:anyType when the restriction
                        // carries its own simpleType
                        if ("simpleContent".Equals(elem) && HasXSChild(child, "simpleType"))
                            continue;
                        throw XsdCompiler.Invalid("", "a simpleType cannot restrict " + baseText);
                    }
                    if (new XsdName(XsdConstants.NsXs, "anySimpleType").Equals(@base))
                        throw XsdCompiler.Invalid("", "a simpleType cannot restrict " + baseText);
                    // 1.1: anyAtomicType may not be the base of a restriction
                    if (new XsdName(XsdConstants.NsXs, "anyAtomicType").Equals(@base) && version != XsdVersion.V10)
                        throw XsdCompiler.Invalid("", "a simpleType cannot restrict " + baseText);
                }
                break;
            case "schema":
            case "redefine":
            case "override":
                CheckTopLevelChildren(el);
                break;
            default:
                break;
        }
        switch (elem)
        {
            case "attribute":
            {
                bool hasRef = XsdNodes.HasAttr(el, "ref");
                bool hasType = XsdNodes.HasAttr(el, "type");
                bool hasST = HasXSChild(el, "simpleType");
                if (XsdNodes.HasAttr(el, "default") && XsdNodes.HasAttr(el, "fixed"))
                    throw XsdCompiler.Invalid("", "xs:attribute has both default and fixed");
                if (hasRef && (hasType || XsdNodes.HasAttr(el, "form") || XsdNodes.HasAttr(el, "name") || hasST))
                    throw XsdCompiler.Invalid("", "xs:attribute ref is not compatible with name/type/form/simpleType");
                if (hasType && hasST)
                    throw XsdCompiler.Invalid("", "xs:attribute has both a type attribute and a simpleType child");
                if (XsdNodes.HasAttr(el, "default"))
                {
                    string use = XsdNodes.AttrOrEmpty(el, "use");
                    if ("required".Equals(use) || "prohibited".Equals(use))
                        throw XsdCompiler.Invalid("", "xs:attribute default requires use=optional");
                }
                if ("xmlns".Equals(XsdNodes.AttrOrEmpty(el, "name")))
                    throw XsdCompiler.Invalid("", "an attribute declaration must not be named xmlns");
                if (XsdNodes.HasAttr(el, "targetNamespace") && XsdNodes.HasAttr(el, "form"))
                    throw XsdCompiler.Invalid("src-attribute.6.2", "xs:attribute has both targetNamespace and form");
                break;
            }
            case "element":
            {
                if (XsdNodes.HasAttr(el, "default") && XsdNodes.HasAttr(el, "fixed"))
                    throw XsdCompiler.Invalid("", "xs:element has both default and fixed");
                if (XsdNodes.HasAttr(el, "ref"))
                {
                    foreach (var attr in new string[] { "name", "type", "form", "nillable", "block", "final", "abstract", "substitutionGroup", "default", "fixed" })
                        if (XsdNodes.HasAttr(el, attr))
                            throw XsdCompiler.Invalid("", "xs:element ref is not compatible with " + attr);
                    if (HasXSChild(el, "simpleType") || HasXSChild(el, "complexType"))
                        throw XsdCompiler.Invalid("", "xs:element ref must not have an inline type");
                }
                if (XsdNodes.HasAttr(el, "type") && (HasXSChild(el, "simpleType") || HasXSChild(el, "complexType")))
                    throw XsdCompiler.Invalid("", "xs:element has both a type attribute and an inline type");
                // abstract/final/substitutionGroup only on a global declaration
                if (!XsdNodes.IsTopLevelParent(el.Parent))
                    foreach (var attr in new string[] { "abstract", "final", "substitutionGroup" })
                        if (XsdNodes.HasAttr(el, attr))
                            throw XsdCompiler.Invalid("", attr + " is not allowed on a local element");
                if (XsdNodes.HasAttr(el, "targetNamespace") && XsdNodes.HasAttr(el, "form"))
                    throw XsdCompiler.Invalid("src-element.4.2", "xs:element has both targetNamespace and form");
                break;
            }
            case "alternative":
            {
                // Type Alternative Representation OK (1.1 section 3.12.3): one and
                // only one of a type attribute, a complexType or a simpleType child
                int types = XsdNodes.HasAttr(el, "type") ? 1 : 0;
                if (HasXSChild(el, "simpleType"))
                    types++;
                if (HasXSChild(el, "complexType"))
                    types++;
                if (types != 1)
                    throw XsdCompiler.Invalid("src-ta", "xs:alternative must have either a type attribute or one inline type");
                break;
            }
            case "whiteSpace":
            {
                // The value is an xs:NMTOKEN of preserve, replace and collapse
                string value = XsdWhiteSpace.CollapseText(XsdNodes.AttrOrEmpty(el, "value"));
                if (!"preserve".Equals(value) && !"replace".Equals(value) && !"collapse".Equals(value))
                    throw XsdCompiler.Invalid("", "facet xs:whiteSpace has an invalid value " + XsdLexHelper.Quote(value));
                break;
            }
            default:
                break;
        }
    }


    private static XsdInvalidException InvalidAt(IXdmNode node, string code, string message)
    {
        return new XsdInvalidException(XsdError.Of(code, message).WithLocation(node.Line, node.Column));
    }


    private static XsdInvalidException Locate(XsdInvalidException ex, IXdmNode el)
    {
        XsdError error = ex.Error;
        if (error.Line != 0 || error.Column != 0)
            return ex;
        return new XsdInvalidException(error.WithLocation(el.Line, el.Column), ex.Messages);
    }

    /// <summary>
    /// go-xslt <code>checkComplexTypeContent</code>: at most one of simpleContent
    /// and complexContent, at most one openContent and one model group, and only
    /// an annotation beside simpleContent or complexContent.
    /// </summary>
    private static void CheckComplexTypeContent(IXdmNode el)
    {
        IXdmNode model = null;
        IXdmNode openContent = null;
        IXdmNode particle = null;
        foreach (var child in XsdNodes.Children(el))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string local = XsdNodes.LocalName(child);
            switch (local)
            {
                case "simpleContent":
                case "complexContent":
                    if (model != null)
                        throw InvalidAt(child, ErrElementContent, "xs:complexType may have only one of xs:simpleContent and xs:complexContent (a second, xs:" +
                            local +
                            ", is not allowed)");
                    model = child;
                    break;
                case "openContent":
                    if (openContent != null)
                        throw InvalidAt(child, ErrElementContent, "xs:complexType may have at most one xs:openContent");
                    openContent = child;
                    break;
                case "group":
                case "all":
                case "choice":
                case "sequence":
                    if (particle != null)
                        throw InvalidAt(child, ErrElementContent, "xs:complexType may have at most one model group (a second, xs:" + local + ", is not allowed)");
                    particle = child;
                    break;
                default:
                    break;
            }
        }
        if (model == null)
            return;
        foreach (var child in XsdNodes.Children(el))
        {
            if (!XsdNodes.IsXSElement(child) || child == model || "annotation".Equals(XsdNodes.LocalName(child)))
                continue;
            throw InvalidAt(child, ErrElementContent, "xs:" +
                XsdNodes.LocalName(child) +
                " is not allowed in an xs:complexType with xs:" +
                XsdNodes.LocalName(model) +
                " (put it inside the xs:restriction or xs:extension)");
        }
    }

    /// <summary>
    /// go-xslt <code>checkContentGrammar</code>: the part of the schema-for-schemas
    /// content model of complexType, simpleContent and complexContent that the
    /// allowed-children sets cannot say, so that no child is accepted and then
    /// ignored. The order inside the implicit content model is checked where the
    /// type is built.
    ///
    /// <pre>
    /// complexType:    annotation?, (simpleContent | complexContent |
    /// (openContent?, (group|all|choice|sequence)?,
    /// (attribute|attributeGroup)*, anyAttribute?, assert*))
    /// simpleContent,
    /// complexContent: annotation?, (restriction | extension)
    /// </pre>
    /// </summary>
    private static void CheckContentGrammar(IXdmNode el)
    {
        string elem = XsdNodes.LocalName(el);
        switch (elem)
        {
            case "complexType":
                CheckComplexTypeContent(el);
                break;
            case "simpleContent":
            case "complexContent":
            {
                IXdmNode body = null;
                foreach (var child in XsdNodes.Children(el))
                {
                    if (!XsdNodes.IsXS(child, "restriction") && !XsdNodes.IsXS(child, "extension"))
                        continue;
                    if (body != null)
                        throw InvalidAt(child, ErrElementContent, "xs:" +
                            elem +
                            " must contain exactly one of xs:restriction and xs:extension (a second, xs:" +
                            XsdNodes.LocalName(child) +
                            ", is not allowed)");
                    body = child;
                }
                if (body == null)
                    throw InvalidAt(el, ErrElementContent, "xs:" + elem + " must contain xs:restriction or xs:extension");
                break;
            }
            default:
                break;
        }
    }

    /// <summary>
    /// go-xslt <code>unboundPrefix</code>: the first name of a QName (list)
    /// attribute value whose prefix is not bound where it is written. Such a name
    /// is no QName and names nothing (src-resolve).
    /// </summary>
    private static string? GetUnboundPrefixName(IXdmNode el, string value)
    {
        // Fast path: no prefix at all
        if (value.IndexOf(':') < 0)
            return null;
        foreach (var name in XsdLexHelper.XmlFields(value))
        {
            int i = name.IndexOf(':');
            if (i > 0)
            {
                string prefix = name[0..i];
                if (!"xml".Equals(prefix) && XsdNodes.LookupPrefix(el, prefix) == null)
                    return name;
            }
        }
        return null;
    }

    /// <summary>The checks of one XSD element (go-xslt <code>validateSchemaAttrs</code> minus the recursion).</summary>
    private static void CheckElement(IXdmNode el, XsdVersion version)
    {
        string elem = XsdNodes.LocalName(el);
        HashSet<string> allowed = AllowedAttrs.Get(elem);
        if (allowed != null)
            foreach (var a in XsdNodes.Attributes(el))
            {
                if (!XsdNodes.NamespaceUri(a).IsEmpty)
                {
                    // Foreign and xsi attributes are permitted
                    continue;
                }
                string attr = XsdNodes.LocalName(a);
                if (!allowed.Contains(attr))
                    throw XsdCompiler.Invalid("", "attribute " + XsdLexHelper.Quote(attr) + " is not allowed on xs:" + elem);
                if (version == XsdVersion.V10)
                {
                    HashSet<string> only11 = Xsd11OnlyAttrs.Get(elem);
                    if (only11 != null && only11.Contains(attr))
                        throw XsdCompiler.Invalid("", "attribute " + XsdLexHelper.Quote(attr) + " of xs:" + elem + " is not allowed in XSD 1.0");
                }
                if (QnameAttrs.Contains(attr))
                {
                    string unbound = GetUnboundPrefixName(el, a.Value);
                    if (unbound != null)
                        throw XsdCompiler.Invalid("src-resolve", "undefined namespace prefix in " + XsdLexHelper.Quote(unbound));
                }
            }
        string lang = XsdNodes.AttrNS(el, XsdConstants.NsXml, "lang");
        if (lang != null && !XsdLexical.IsLanguage(lang))
            throw XsdCompiler.Invalid("", "xml:lang " + XsdLexHelper.Quote(lang) + " is not a valid xs:language");
        // Element-only content everywhere except inside appinfo/documentation
        if (!"appinfo".Equals(elem) && !"documentation".Equals(elem))
            foreach (var child in XsdNodes.Children(el))
            {
                if (child.IsText && !child.Value .Strip().IsEmpty)
                    throw XsdCompiler.Invalid("", "character data is not allowed inside xs:" + elem);
                if (child.IsElement && !XsdConstants.NsXs.Equals(XsdNodes.NamespaceUri(child)))
                    throw XsdCompiler.Invalid("", "element {" +
                        XsdNodes.NamespaceUri(child) +
                        "}" +
                        XsdNodes.LocalName(child) +
                        " is not allowed inside xs:" +
                        elem);
            }
        HashSet<string> allowedChildren = AllowedChildren.Get(elem);
        if (allowedChildren != null)
            foreach (var child in XsdNodes.Children(el))
            {
                if (!XsdNodes.IsXSElement(child))
                    continue;
                string childText = XsdNodes.LocalName(child);
                if (version == XsdVersion.V10 && "all".Equals(elem) && "any".Equals(childText))
                    throw XsdCompiler.Invalid("", "an XSD 1.0 xs:all group may contain only element declarations");
                if (version == XsdVersion.V10 && Xsd11OnlyElements.Contains(childText))
                    throw InvalidAt(child, "", "xs:" + childText + " is an XSD 1.1 construct (not valid in a 1.0 schema)");
                if (!allowedChildren.Contains(childText))
                    throw XsdCompiler.Invalid("", "element xs:" + childText + " is not allowed inside xs:" + elem);
            }
        if ("element".Equals(elem))
        {
            // Grammar order: the inline type precedes the identity constraints
            bool seenIC = false;
            foreach (var child in XsdNodes.Children(el))
            {
                if (!XsdNodes.IsXSElement(child))
                    continue;
                switch (XsdNodes.LocalName(child))
                {
                    case "unique":
                    case "key":
                    case "keyref":
                        seenIC = true;
                        break;
                    case "simpleType":
                    case "complexType":
                        if (seenIC)
                            throw XsdCompiler.Invalid("", "xs:" + XsdNodes.LocalName(child) + " must precede the identity constraints of xs:element");
                        break;
                    default:
                        break;
                }
            }
        }
        // At most one xs:annotation, as the first child; only schema, redefine and
        // override may carry several, interspersed
        switch (elem)
        {
            case "schema":
            case "redefine":
            case "override":
            case "appinfo":
            case "documentation":
                break;
            default:
            {
                bool seenOther = false;
                int annots = 0;
                foreach (var child in XsdNodes.Children(el))
                {
                    if (!XsdNodes.IsXSElement(child))
                        continue;
                    if ("annotation".Equals(XsdNodes.LocalName(child)))
                    {
                        annots++;
                        if (annots > 1)
                            throw XsdCompiler.Invalid("", "xs:" + elem + " may have at most one xs:annotation");
                        if (seenOther)
                            throw XsdCompiler.Invalid("", "xs:annotation must be the first child of xs:" + elem);
                    }
                    else
                        seenOther = true;
                }
                break;
            }
        }
        CheckContentGrammar(el);
        CheckOccurs(el);
        CheckDeclConstraints(el, version);
        // restriction/extension children depend on the context
        Dictionary<string, HashSet<string>> allowedD = DerivChildrenByParent.Get(elem);
        if (allowedD != null)
            foreach (var body in XsdNodes.Children(el))
            {
                if (!XsdNodes.IsXS(body, "restriction") && !XsdNodes.IsXS(body, "extension"))
                    continue;
                HashSet<string> allowedBody = allowedD.Get(XsdNodes.LocalName(body));
                foreach (var child in XsdNodes.Children(body))
                {
                    if (!XsdNodes.IsXSElement(child))
                        continue;
                    if (allowedBody == null || !allowedBody.Contains(XsdNodes.LocalName(child)))
                        throw XsdCompiler.Invalid("", "element xs:" +
                            XsdNodes.LocalName(child) +
                            " is not allowed inside xs:" +
                            XsdNodes.LocalName(body));
                }
            }
    }

    /// <summary>
    /// go-xslt <code>validateAttrValues</code>: every XSD element below (and
    /// including) the given one has valid boolean, enumeration, block/final and
    /// id attribute values; ids are unique per document.
    /// </summary>
    internal static void ValidateAttrValues(IXdmNode root, XsdVersion version)
    {
        HashSet<string> seenIDs = new();
        List<IXdmNode> stack = new();
        stack.Add(root);
        while (stack.IsNotEmpty)
        {
            IXdmNode cur = stack.RemoveLast();
            if (XsdNodes.IsXSElement(cur))
                CheckAttrValues(cur, seenIDs, version);
            List<IXdmNode> children = XsdNodes.Children(cur);
            for (int i = children.Count - 1; i >= 0; i--)
                if (children.Get(i).IsElement)
                    stack.Add(children.Get(i));
        }
    }

    /// <summary>
    /// go-xslt <code>validateSchemaAttrs</code>: the schema-for-schemas checks of
    /// every XSD element below (and including) the given one, not descending into
    /// appinfo/documentation.
    /// </summary>
    internal static void ValidateSchemaAttrs(IXdmNode root, XsdVersion version)
    {
        List<IXdmNode> stack = new();
        stack.Add(root);
        while (stack.IsNotEmpty)
        {
            IXdmNode cur = stack.RemoveLast();
            bool xs = XsdNodes.IsXSElement(cur);
            if (xs)
            {
                try
                {
                    CheckElement(cur, version);
                }
                catch (XsdInvalidException ex)
                {
                    // The error leaves with the position of the element it concerns
                    throw Locate(ex, cur);
                }
                string local = XsdNodes.LocalName(cur);
                if ("appinfo".Equals(local) || "documentation".Equals(local))
                {
                    // Arbitrary content: nothing below is schema grammar
                    continue;
                }
            }
            List<IXdmNode> children = XsdNodes.Children(cur);
            for (int i = children.Count - 1; i >= 0; i--)
                if (children.Get(i).IsElement)
                    stack.Add(children.Get(i));
        }
    }
}
