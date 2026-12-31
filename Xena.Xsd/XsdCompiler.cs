// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The schema loader (go-xslt <code>loader.go</code> and the
/// <code>compiler</code> struct): parses schema documents, resolves the
/// include/import/redefine graph, registers and compiles the components in
/// dependency order, and runs the whole-schema checks. One instance compiles
/// one schema set.
/// 
/// The work is split over helper classes that share this compiler's state:
/// XsdDocumentCollector (<code>imports.go</code>),
/// XsdSimpleTypeParser (simple types and facets),
/// XsdComponentParser (complex types, particles, attributes -
/// <code>structure.go</code>), XsdComponentChecks (the whole-schema
/// checks of <code>structure.go</code>), XsdIdentityCompiler (the
/// compile-time half of <code>identity.go</code>) and
/// XsdSchemaForSchemas (<code>schemavalid.go</code>).
/// </summary>
sealed class XsdCompiler
{
    /// <summary>The schema document an empty schema set compiles from.</summary>
    internal static readonly string EmptySchemaDoc = "<xs:schema xmlns:xs=\"" + XsdConstants.NsXs + "\"/>";

    /// <summary>
    /// The maximum nesting of schema components (particles, local declarations,
    /// inline types) and of dependency walks. go-xslt relies on its growable
    /// stack; the bound keeps a crafted schema from overflowing the Java stack.
    /// </summary>
    internal const int MaxNesting = 1000;

    /// <summary>XSD 1.1 built-in datatypes; naming one in a 1.0 schema is a reference error.</summary>
    private static readonly HashSet<string> Xsd11OnlyBuiltin = ["dateTimeStamp", "dayTimeDuration", "yearMonthDuration", "precisionDecimal", "error"];

    /// <summary>A pending top-level component: its declaration plus the document it came from.</summary>
    internal sealed record Work(XsdSchemaDocument Sd, IXdmNode Node)
    {}

    /// <summary>
    /// A simple type derivation dependency. A hard edge (restriction base, list
    /// item type) closing a cycle is a circular derivation; a union member edge
    /// is soft.
    /// </summary>
    private sealed record StDep(XsdName Name, bool Hard)
    {}

    /// <summary>
    /// The xs:simpleType written in a restriction of the simple content of a
    /// base type.
    /// </summary>
    internal sealed record InlinedSimple(XsdSimpleType St, IXsdType? Base)
    {}

    /// <summary>An element declaration with a default or fixed value.</summary>
    private sealed record ValuedElement(XsdElementDecl Decl, IXdmNode Node)
    {}

    internal readonly XsdVersion version;
    internal readonly bool keepDocs;
    internal readonly XsdFileAccess fileAccess;
    internal XsdSchema? schema;

    internal string tns = "";
    internal bool elementQualified;
    internal bool attributeQualified;
    internal string finalDefault = "";
    internal string blockDefault = "";
    internal HashSet<string> imports = new();
    /// <summary>The document currently being compiled.</summary>
    internal XsdSchemaDocument? curDoc;
    /// <summary>Every identity constraint, for the cross-checks.</summary>
    internal readonly List<XsdIdentityConstraint> allICs = new();
    internal OrderedDictionary<XsdName, XsdModelGroup> groups = new();
    internal OrderedDictionary<XsdName, XsdAttributeGroup> attrGroups = new();
    /// <summary>
    /// The pre-redefine components: a reference to a redefined name from inside
    /// the xs:redefine element denotes the original.
    /// </summary>
    internal Dictionary<XsdName, IXsdType> redefineType = new();
    internal Dictionary<XsdName, XsdModelGroup> redefineGroup = new();
    internal Dictionary<XsdName, XsdAttributeGroup> redefineAttrGroup = new();
    /// <summary>The names of every declared xs:notation, in Clark form.</summary>
    internal readonly HashSet<string> notations = new();
    /// <summary>Each schema document's targetNamespace by resolved path.</summary>
    internal Dictionary<string, string> tnsByPath = new();
    /// <summary>Per redefined document path, the "kind name" identities redefined into it.</summary>
    internal Dictionary<string, HashSet<string>> redefTargets = new();
    /// <summary>XSD 1.1 identity-constraint @ref placeholders awaiting resolution.</summary>
    internal readonly List<XsdIdentityConstraint> iCRefs = new();
    /// <summary>Which document redefines which (by path), for src-redefine.2.</summary>
    internal Dictionary<string, List<string>> redefineEdges = new();
    /// <summary>Every complex type as it is parsed, named and anonymous.</summary>
    internal readonly List<XsdComplexType> allCTs = new();
    /// <summary>The inline simple types of simple content restrictions, see ._checkInlinedSimpleTypes().</summary>
    internal readonly List<InlinedSimple> inlinedSimpleTypes = new();
    /// <summary>The element declarations whose value constraint is checked at the end, see ._checkElementValues().</summary>
    private readonly List<ValuedElement> valuedElements = new();
    /// <summary>The element declarations, global and local, with type alternatives.</summary>
    internal readonly List<XsdElementDecl> alternated = new();

    internal readonly XsdDocumentCollector collector;
    internal readonly XsdSimpleTypeParser simpleTypes;
    internal readonly XsdComponentParser components;
    internal readonly XsdComponentChecks checks;
    internal readonly XsdIdentityCompiler identity;

    private int nesting;

    /// <summary>
    /// Create a compiler for one schema set. The helpers for document
    /// collection, simple types, other components, component checks and
    /// identity constraints are created here and share this compiler's state.
    /// </summary>
    internal XsdCompiler(XsdVersion version, XsdCompileOptions options)
    {
        this.version = version;
        this.keepDocs = options.IsKeepDocumentation;
        this.fileAccess = options.FileAccess;
        this.collector = new XsdDocumentCollector(this);
        this.simpleTypes = new XsdSimpleTypeParser(this);
        this.components = new XsdComponentParser(this);
        this.checks = new XsdComponentChecks(this);
        this.identity = new XsdIdentityCompiler(this);
    }

    /// <summary>
    /// go-xslt <code>seedXSIAttributes</code>: the four attributes of the XSI
    /// namespace every schema implicitly contains.
    /// </summary>
    private static void SeedXSIAttributes(XsdSchema schema)
    {
        XsdSimpleType uriList = new XsdSimpleType();
        uriList.variety = XsdVariety.List;
        uriList.item = XsdSimpleType.Builtin(AtomicType.AnyUri);
        OrderedDictionary<string, XsdSimpleType> attrs = new();
        attrs["type"] = XsdSimpleType.Builtin(AtomicType.QName);
        attrs["nil"] = XsdSimpleType.Builtin(AtomicType.Boolean);
        attrs["schemaLocation"] = uriList;
        attrs["noNamespaceSchemaLocation"] = XsdSimpleType.Builtin(AtomicType.AnyUri);
        foreach (var entry in attrs)
        {
            XsdName n = new XsdName(XsdConstants.NsXsi, entry.Key);
            schema.attributes[n] = new XsdAttributeDecl(n, entry.Value);
        }
    }

    /// <summary>
    /// Fill the global element declaration that pass 1 registered for an
    /// xs:element child of xs:schema (a missing one is created and registered).
    /// Type, documentation, nillable, block, final, default and fixed come from
    /// .fillElementCommon, and the value constraint is checked against
    /// the type. <code>substitutionGroup</code> is a single QName in 1.0 and a
    /// whitespace-separated QName list in 1.1 (the element then joins every named
    /// group); the groups themselves are built later. Also reads
    /// <code>abstract</code>, the identity constraints and the 1.1 type
    /// alternatives.
    /// </summary>
    private void ParseGlobalElement(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string nameText = XsdNodes.DeclName(node);
        if (nameText.Length == 0)
            throw new XsdUnsupportedException("global element without a name");
        XsdName name = new XsdName(this.tns, nameText);
        XsdElementDecl? decl = this.schema!.elements.Get(name);
        if (decl == null)
        {
            decl = new XsdElementDecl(name);
            this.schema.elements[name] = decl;
        }
        FillElementCommon(decl, node);
        CheckElementValue(decl, node);
        string? sg = XsdNodes.Attr(node, "substitutionGroup");
        if (sg != null)
        {
            decl.substGroups = new();
            if (IsXsd10)
            {
                // 1.0: the attribute is a single QName, no list
                if (!XsdLexHelper.ValidQNameLexical(JavaText.Strip(sg)))
                    throw Invalid("", "invalid QName in substitutionGroup " + XsdLexHelper.Quote(sg));
                decl.substGroups.Add(XsdNodes.ResolveQName(node, sg));
            }
            else
            {
                // 1.1: xs:QNameList - the element joins every named group
                foreach (var token in XsdLexHelper.XmlFields(sg))
                    decl.substGroups.Add(XsdNodes.ResolveQName(node, token));
                // A missing head is no error of a 1.0 schema (1.0 section 5.3, the
                // missing components of the W3C suite's missing001), but it is in 1.1
                foreach (var head in decl.substGroups)
                    if (!this.schema.elements.ContainsKey(head) || !ReachableNS(head.Space))
                        throw Invalid("src-resolve", "the substitution group head " + head + " of element " + name + " is not declared");
            }
        }
        decl.@abstract = XsdNodes.AttrIs(node, "abstract", "true");
        decl.constraints = this.identity.ParseIdentityConstraints(node);
        decl.alternatives = this.components.ParseAlternatives(node);
        if (decl.alternatives.Count != 0)
            this.alternated.Add(decl);
    }

    /// <summary>
    /// Fill the global attribute declaration that pass 1 registered for an
    /// xs:attribute child of xs:schema (a missing one is created and registered):
    /// the simple type, documentation, messages, the 1.1
    /// <code>inheritable</code> flag and the default or fixed value, which is then
    /// checked against the type.
    /// </summary>
    private void ParseGlobalAttribute(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string nameText = XsdNodes.DeclName(node);
        if (nameText.Length == 0)
            throw new XsdUnsupportedException("global attribute without a name");
        XsdName name = new XsdName(this.tns, nameText);
        XsdAttributeDecl? decl = this.schema!.attributes.Get(name);
        if (decl == null)
        {
            decl = new XsdAttributeDecl(name);
            this.schema.attributes[name] = decl;
        }
        XsdSimpleType st = AttributeType(node);
        decl.type = st;
        decl.docs = DocsOf(node);
        decl.msgs = XsdMessages.MessagesOf(node);
        decl.inheritable = XsdNodes.BoolAttrTrue(node, "inheritable");
        string? @default = XsdNodes.Attr(node, "default");
        if (@default != null)
        {
            decl.@default = @default;
            decl.hasDefault = true;
        }
        string? @fixed = XsdNodes.Attr(node, "fixed");
        if (@fixed != null)
        {
            decl.@fixed = @fixed;
            decl.hasFixed = true;
        }
        if (decl.hasDefault || decl.hasFixed)
            decl.valueConstraintScope = XsdNodes.NamespaceScopeOf(node);
        CheckValueConstraint(st, node);
    }

    /// <summary>
    /// The same-kind references to a name below a node, in document order
    /// (iterative walk).
    /// </summary>
    private static List<IXdmNode> CollectSelfRefs(IXdmNode node, string kind, XsdName self, bool firstOnly)
    {
        List<IXdmNode> ret = new();
        List<IXdmNode> stack = new();
        List<IXdmNode> children = XsdNodes.Children(node);
        for (int i = children.Count - 1; i >= 0; i--)
            stack.Add(children[i]);
        while (stack.Count != 0)
        {
            IXdmNode cur = stack.RemoveLast();
            if (!cur.IsElement)
                continue;
            if (XsdNodes.IsXS(cur, kind))
            {
                string? @ref = XsdNodes.Attr(cur, "ref");
                if (@ref != null && XsdNodes.ResolveQName(cur, @ref).Equals(self))
                {
                    ret.Add(cur);
                    if (firstOnly)
                        return ret;
                }
            }
            List<IXdmNode> kids = XsdNodes.Children(cur);
            for (int i = kids.Count - 1; i >= 0; i--)
                stack.Add(kids[i]);
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>redefineHasSelfRef</code>: whether the redefinition contains a
    /// same-kind reference to the name being redefined.
    /// </summary>
    private static bool RedefineHasSelfRef(IXdmNode node, string kind, XsdName self)
    {
        return CollectSelfRefs(node, kind, self, true).Count != 0;
    }

    /// <summary>
    /// go-xslt <code>checkRedefineSyntax</code>: no name may be redefined twice
    /// in the same xs:redefine, and a redefined group/attributeGroup may refer to
    /// itself at most once, with minOccurs = maxOccurs = 1.
    /// </summary>
    private void CheckRedefineSyntax(List<Work> redefs)
    {
        Dictionary<IXdmNode, HashSet<string>> seen = new();
        foreach (var w in redefs)
        {
            string name = XsdNodes.DeclName(w.Node);
            string kind = XsdNodes.LocalName(w.Node);
            HashSet<string> perParent = seen.ComputeIfAbsent(w.Node.Parent!, k => new());
            if (!perParent.Add(kind + " " + name))
                throw Invalid("src-redefine.6.1.1", kind + " " + XsdLexHelper.Quote(name) + " is redefined twice in one xs:redefine");
            if (!"group".Equals(kind) && !"attributeGroup".Equals(kind))
                continue;
            XsdName self = new XsdName(w.Sd.tns, name);
            List<IXdmNode> refs = CollectSelfRefs(w.Node, kind, self, false);
            if (refs.Count > 1)
                throw Invalid("src-redefine.6.1.1", "redefined " + kind + " " + XsdLexHelper.Quote(name) + " refers to itself more than once");
            foreach (IXdmNode @ref in refs)
            {
                string? min = XsdNodes.Attr(@ref, "minOccurs");
                string? max = XsdNodes.Attr(@ref, "maxOccurs");
                if ((min != null && !"1".Equals(min)) || (max != null && !"1".Equals(max)))
                    throw Invalid("src-redefine.6.1.2", "the self-reference in redefined " +
                        kind +
                        " " +
                        XsdLexHelper.Quote(name) +
                        " must have minOccurs = maxOccurs = 1");
            }
        }
    }

    /// <summary>
    /// go-xslt <code>attrGroupRestrictsOK</code>: the restriction reading of
    /// src-redefine.7.2.2 - the redefined attributeGroup may drop nothing
    /// required, add nothing the original's wildcard does not admit, and must
    /// preserve fixed values (compared as values); its wildcard must be a subset
    /// of the original's with a processContents at least as strong (1.0 section
    /// 3.4.6 derivation-ok-restriction clauses 2 to 4).
    /// </summary>
    private void AttrGroupRestrictsOK(XsdAttributeGroup @new, XsdAttributeGroup orig, XsdName name)
    {
        XsdWildcard? nw = @new.wildcard;
        XsdWildcard? ow = orig.wildcard;
        if (nw != null &&
            (ow == null ||
            !XsdRestrictionChecker.NsSubset(nw, ow, this.version) ||
            XsdWildcard.ProcessRank(nw.process) < XsdWildcard.ProcessRank(ow.process) ||
            !XsdComponentChecks.WcNameSubsetOK(nw, ow)))
            throw Invalid("src-redefine.7.2.2", "the wildcard of the redefined attributeGroup " + name + " is not a restriction of the original's");
        Dictionary<XsdName, XsdAttributeUse> byName = new();
        foreach (var use in orig.uses)
            byName[use.decl!.name] = use;
        HashSet<XsdName> newNames = new();
        foreach (var use in @new.uses)
            newNames.Add(use.decl!.name);
        foreach (var ou in orig.uses)
            if (ou.required && !newNames.Contains(ou.decl!.name))
                throw Invalid("src-redefine.7.2.2", "redefined attributeGroup " + name + " drops required attribute " + ou.decl.name);
        foreach (var use in @new.uses)
        {
            XsdAttributeUse? ou = byName.GetValueOrDefault(use.decl!.name);
            if (ou == null)
            {
                if (ow == null || !ow.Matches(use.decl.name))
                    throw Invalid("src-redefine.7.2.2", "redefined attributeGroup " + name + " adds attribute " + use.decl.name);
                continue;
            }
            if (ou.required && !use.required)
                throw Invalid("src-redefine.7.2.2", "redefined attributeGroup " + name + " weakens required attribute " + use.decl.name);
            if (ou.decl!.type != null &&
                use.decl.type != null &&
                !XsdComponentChecks.TypeRestrictsFrom(use.decl.type, ou.decl.type))
                throw Invalid("src-redefine.7.2.2", "redefined attributeGroup " +
                    name +
                    " changes the type of " +
                    use.decl.name +
                    " to one not derived from the original");
            if (ou.hasFixed)
                if (use.hasDefault ||
                    !use.hasFixed ||
                    !XsdSimpleTypeValidator.SameFixed(ou.decl.type, use.@fixed, use.valueConstraintScope, ou.@fixed, ou.valueConstraintScope, this.version))
                    throw Invalid("src-redefine.7.2.2", "redefined attributeGroup " +
                        name +
                        " does not preserve the fixed value of " +
                        use.decl.name);
        }
    }

    /// <summary>
    /// go-xslt <code>redefineSelfDerives</code>: a redefined simpleType must be a
    /// restriction of the type it redefines, a redefined complexType must derive
    /// from itself.
    /// </summary>
    private bool RedefineSelfDerives(IXdmNode node, XsdName name)
    {
        IXdmNode? deriv = null;
        if ("simpleType".Equals(XsdNodes.LocalName(node)))
            deriv = XsdNodes.FirstXSChild(node, "restriction")!;
        else
            foreach (var modelText in new string[] { "complexContent", "simpleContent" })
            {
                IXdmNode? model = XsdNodes.FirstXSChild(node, modelText);
                if (model != null)
                {
                    deriv = XsdNodes.FirstXSChild(model, "restriction")!;
                    if (deriv == null)
                        deriv = XsdNodes.FirstXSChild(model, "extension")!;
                    break;
                }
            }
        if (deriv == null)
            return false;
        string? @base = XsdNodes.Attr(deriv, "base");
        if (@base == null)
            return false;
        XsdName baseName = XsdNodes.ResolveQName(deriv, @base);
        return baseName.Equals(name);
    }

    /// <summary>
    /// go-xslt <code>applyRedefinitions</code>: install xs:redefine
    /// redefinitions over the compiled originals, innermost first; each original
    /// is snapshotted at application time, then the redefinition is compiled into
    /// the original component in place, so existing references see it.
    /// </summary>
    private void ApplyRedefinitions(List<Work> redefs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        CheckRedefineSyntax(redefs);
        List<Work> applied = new(redefs);
        applied.Reverse();
        foreach (var w in applied)
        {
            string name = XsdNodes.DeclName(w.Node);
            XsdName k = new XsdName(w.Sd.tns, name);
            string kind = XsdNodes.LocalName(w.Node);
            bool found = false;
            switch (kind)
            {
                case "simpleType":
                case "complexType":
                {
                    IXsdType? orig = this.schema!.types.Get(k);
                    if (orig is XsdComplexType ct)
                    {
                        XsdComplexType copy = ct.ShallowCopy;
                        this.redefineType[k] = copy;
                        // The type that is redefined has to be correct as well
                        this.allCTs.Add(copy);
                        found = true;
                    }
                    else
                        if (orig is XsdSimpleType st)
                        {
                            this.redefineType[k] = st.ShallowCopy;
                            found = true;
                        }
                    break;
                }
                case "group":
                {
                    XsdModelGroup? orig = this.groups.Get(k);
                    if (orig != null)
                    {
                        this.redefineGroup[k] = orig.ShallowCopy;
                        found = true;
                    }
                    break;
                }
                case "attributeGroup":
                {
                    XsdAttributeGroup? orig = this.attrGroups.Get(k);
                    if (orig != null)
                    {
                        this.redefineAttrGroup[k] = orig.ShallowCopy;
                        found = true;
                    }
                    break;
                }
                default:
                    break;
            }
            if (!found)
                throw Invalid("src-redefine", "redefined " + kind + " " + k + " is not present in the redefined schema");
            SetDoc(w.Sd);
            switch (kind)
            {
                case "simpleType":
                {
                    if (!RedefineSelfDerives(w.Node, k))
                        throw Invalid("src-redefine.5", "redefined simpleType " + k + " must restrict itself");
                    if (!(this.schema!.types.Get(k) is XsdSimpleType st))
                        throw Invalid("src-redefine.5", "redefined simpleType " + k + " redefines a complex type");
                    st.Reset(k);
                    this.simpleTypes.ParseSimpleTypeInto(st, w.Node);
                    break;
                }
                case "complexType":
                {
                    if (!RedefineSelfDerives(w.Node, k))
                        throw Invalid("src-redefine.6", "redefined complexType " + k + " must derive from itself");
                    if (!(this.schema!.types.Get(k) is XsdComplexType ct))
                        throw Invalid("src-redefine.6", "redefined complexType " + k + " redefines a simple type");
                    ct.Reset(k);
                    this.components.ParseComplexTypeInto(ct, w.Node);
                    break;
                }
                case "group":
                {
                    XsdModelGroup group = this.components.ParseGroupBody(w.Node);
                    // src-redefine.6.2.2: with no self-reference the redefinition must be
                    // a valid restriction of the original
                    if (!RedefineHasSelfRef(w.Node, "group", k))
                    {
                        XsdRestrictionChecker rc = new XsdRestrictionChecker(this.schema!);
                        XsdParticle rp = new XsdParticle(1, 1, group);
                        XsdParticle bp = new XsdParticle(1, 1, this.redefineGroup.GetValueOrDefault(k)!);
                        if (!rc.ParticleRestrictsOK(rp, bp))
                            throw Invalid("src-redefine.6.2.2", "redefined group " + k + " is not a valid restriction of the original");
                    }
                    this.groups.Get(k)!.AssignFrom(group);
                    break;
                }
                case "attributeGroup":
                {
                    XsdAttributeGroup ag = this.components.ParseAttrGroupBody(w.Node);
                    // src-redefine.7.2.2: with no self-reference the uses must be a valid
                    // restriction of the original's
                    if (!RedefineHasSelfRef(w.Node, "attributeGroup", k))
                        AttrGroupRestrictsOK(ag, this.redefineAttrGroup.GetValueOrDefault(k)!, k);
                    this.attrGroups.Get(k)!.AssignFrom(ag);
                    break;
                }
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>redefined</code>: apply the redefinitions of one component
    /// right after it was built, and take them out of the pending list, so that
    /// what is built after it and refers to it, and the values checked against
    /// it, see the redefined one (XSD 1.1 Part 1, 4.2.4).
    /// </summary>
    private void ApplyRedefinitionsOf(List<Work> redefs, string kind, XsdName name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<Work> of = new();
        foreach (var w in redefs)
            if (XsdNodes.IsXS(w.Node, kind) && new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node)).Equals(name))
                of.Add(w);
        if (of.Count == 0)
            return;
        redefs.RemoveAll(of.Contains);
        ApplyRedefinitions(of);
    }

    /// <summary>go-xslt <code>checkSubstGroupCycles</code>.</summary>
    private void CheckSubstGroupCycles()
    {
        foreach (var start in this.schema!.elements.Values)
        {
            // Iterative DFS over the affiliation graph; a name on the current path
            // reached again is a cycle
            HashSet<XsdName> onPath = new();
            List<XsdElementDecl> pathDecls = new();
            List<int> pathIndex = new();
            onPath.Add(start.name);
            pathDecls.Add(start);
            pathIndex.Add((0));
            while (pathDecls.Count != 0)
            {
                int top = pathDecls.Count - 1;
                XsdElementDecl decl = pathDecls[top];
                int index = pathIndex[top];
                if (index >= decl.substGroups.Count)
                {
                    onPath.Remove(decl.name);
                    pathDecls.RemoveLast();
                    pathIndex.RemoveLast();
                    continue;
                }
                pathIndex.Set(top, (index + 1));
                XsdElementDecl? head = this.schema.elements.Get(decl.substGroups[index]);
                if (head == null)
                    continue;
                if (onPath.Contains(head.name))
                    throw Invalid("", "cyclic substitution group");
                onPath.Add(head.name);
                pathDecls.Add(head);
                pathIndex.Add((0));
            }
        }
    }

    /// <summary>go-xslt <code>buildSubstitutionGroups</code>: index each head to its direct members.</summary>
    private void BuildSubstitutionGroups()
    {
        foreach (var decl in this.schema!.elements.Values)
            foreach (var head in decl.substGroups)
                this.schema.substMembers.ComputeIfAbsent(head, k => new()).Add(decl);
    }

    /// <summary>
    /// go-xslt <code>inheritSubstGroupTypes</code>: an element declared with
    /// neither type nor inline type takes the type of its (first)
    /// substitution-group head.
    /// </summary>
    private void InheritSubstGroupTypes()
    {
        foreach (var decl in this.schema!.elements.Values)
        {
            if (!decl.typeDefaulted || decl.substGroups.Count == 0)
                continue;
            HashSet<XsdName> seen = new();
            XsdElementDecl cur = decl;
            while (cur.substGroups.Count != 0 && !seen.Contains(cur.name))
            {
                seen.Add(cur.name);
                XsdElementDecl? head = this.schema.elements.Get(cur.substGroups[0]);
                if (head == null)
                    break;
                if (!head.typeDefaulted || head.substGroups.Count == 0)
                {
                    if (head.type != null)
                        decl.type = head.type;
                    break;
                }
                cur = head;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkTypeCycles</code>: a type may not take part in its own
    /// derivation chain.
    /// </summary>
    private void CheckTypeCycles()
    {
        foreach (var entry in this.schema!.types)
        {
            HashSet<IXsdType> seen = new();
            IXsdType? cur = entry.Value;
            for (int n = 0; cur != null && n < 256; n++)
            {
                if (!seen.Add(cur))
                    throw Invalid("ct-props-correct.3", "circular type derivation involving " + entry.Key);
                if (cur is XsdComplexType ct)
                    cur = ct.baseType;
                else
                    if (cur is XsdSimpleType st)
                        cur = st.@base;
                    else
                        cur = null;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkIDAttributeUses</code>: ct-props-correct.5 (XSD 1.0
    /// only) - no two attribute uses whose types are or derive from xs:ID.
    /// </summary>
    /// <summary>
    /// go-xslt <code>checkInlinedSimpleTypes</code>: the inline simple type of a
    /// simple content restriction must be derived from the content type it
    /// restricts (derivation-ok-restriction 5.1.1, 1.1 5.2.2.1), checked once
    /// every type is complete. Mixed content has no type to derive from.
    /// </summary>
    private void CheckInlinedSimpleTypes()
    {
        foreach (InlinedSimple @in in this.inlinedSimpleTypes)
        {
            if (!(@in.Base is XsdComplexType ct) || ct.kind != XsdContentKind.Simple)
                continue;
            XsdSimpleType? bst = XsdComponentParser.SimpleContentType(@in.Base);
            if (bst != null && !XsdSimpleType.IsURTypeOf(bst) && !XsdComponentChecks.TypeRestrictsFrom(@in.St, bst))
                throw Invalid("derivation-ok-restriction.5.1.1", "the inline simple type is not derived from the base's content type");
        }
    }

    /// <summary>
    /// go-xslt <code>checkElementValues</code>: the inline simple types of simple
    /// content restrictions, then the value constraints of the element
    /// declarations whose type is no simple type, once every type is complete.
    /// The content a value stands for has no elements, so a mixed content model
    /// must admit that (cos-valid-default 2.2.2).
    /// </summary>
    private void CheckElementValues()
    {
        CheckInlinedSimpleTypes();
        foreach (var ve in this.valuedElements)
        {
            CheckValueConstraint(ve.Decl.type, ve.Node);
            if (ve.Decl.type is XsdComplexType ct &&
                ct.kind == XsdContentKind.Mixed &&
                !XsdComponentChecks.ParticleEmptiable(this.schema!.EffectiveParticle(ct), 0))
                throw Invalid("cos-valid-default.2.2.2", "element " + ve.Decl.name.Local + " has a value constraint, but its type requires child elements");
        }
    }

    /// <summary>
    /// go-xslt <code>blockedMethod</code>: a derivation method on the way from a
    /// type to a base that the declaration or the complex base blocks.
    /// </summary>
    private static string? BlockedMethod(IXsdType? type, IXsdType? @base, HashSet<string> blocked)
    {
        XsdComplexType? bc = @base is XsdComplexType x ? x : null;
        if (type == @base || (blocked.Count == 0 && (bc == null || bc.block.Count == 0)))
            return null;
        foreach (var method in XsdDerivation.DerivationMethodsTo(type, @base))
            if (blocked.Contains(method) || (bc != null && bc.block.Contains(method)))
                return method;
        return null;
    }

    private void CheckIDAttributeUses()
    {
        if (!IsXsd10)
            return;
        foreach (var ct in this.allCTs)
        {
            int n = 0;
            foreach (var use in this.schema!.EffectiveAttrs(ct).Uses)
            {
                if (use.prohibited || use.decl!.type == null)
                    continue;
                if (use.decl.type.ResolvePrim() == AtomicType.Id)
                {
                    n++;
                    if (n > 1)
                        throw Invalid("ct-props-correct.5", "complex type " + ct.name + " has more than one ID-typed attribute");
                }
            }
        }
    }

    /// <summary>
    /// go-xslt <code>simpleTypeDeps</code>: the named simple types a definition
    /// derives from (restriction base, list item type, union member types).
    /// </summary>
    private static List<StDep> SimpleTypeDeps(IXdmNode node)
    {
        List<StDep> ret = new();
        // Iterative over the anonymous simple types inside: they are built with
        // the type, so what they are derived from has to be there first as well
        List<IXdmNode> types = new();
        List<bool> typesHard = new();
        types.Add(node);
        typesHard.Add(false);
        while (types.Count != 0)
        {
            IXdmNode type = types.RemoveLast();
            bool outerHard = typesHard.RemoveLast();
            foreach (var child in XsdNodes.Children(type))
            {
                string? @ref = null;
                bool hard = true;
                if (XsdNodes.IsXS(child, "restriction"))
                    @ref = XsdNodes.Attr(child, "base")!;
                else
                    if (XsdNodes.IsXS(child, "list"))
                        @ref = XsdNodes.Attr(child, "itemType")!;
                    else
                        if (XsdNodes.IsXS(child, "union"))
                        {
                            @ref = XsdNodes.Attr(child, "memberTypes")!;
                            hard = false;
                        }
                        else
                            continue;
                // An edge inside an anonymous type of a hard edge is hard as well
                bool edgeHard = hard || outerHard;
                if (@ref != null)
                    foreach (var q in XsdLexHelper.XmlFields(@ref))
                        ret.Add(new StDep(XsdNodes.ResolveQName(child, q), edgeHard));
                foreach (var inline in XsdNodes.Children(child))
                    if (XsdNodes.IsXS(inline, "simpleType"))
                    {
                        types.Add(inline);
                        typesHard.Add((edgeHard));
                    }
            }
        }
        return ret;
    }

    /// <summary>
    /// Depth-first visit of the named simple types for the build order: every
    /// named simple type a definition depends on (see ._simpleTypeDeps)
    /// is appended to <code>aOrder</code> before the definition itself. A
    /// dependency that is not a top-level simple type of the set (a built-in, or
    /// an unknown name) is marked visited and ignored here.
    /// 
    /// A back edge to a type still on the current path is a circular
    /// derivation. In 1.1 every such cycle sets <code>aHardCycle[0]</code>; in
    /// 1.0 only a cycle with at least one hard edge (restriction base or list
    /// item type) does, so that a cycle made only of union member edges is
    /// tolerated. The caller raises the error. Nesting is bounded by
    /// .enterNesting().
    /// </summary>
    private void VisitSimpleType(XsdName name, Dictionary<XsdName, Work> byName, List<Work> redefs, Dictionary<XsdName, int> visited, List<XsdName> stack, List<bool> edgeHard, List<Work> order, bool[] hardCycle)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int? state = visited.Get(name);
        if (state != null && state.Value == 1)
        {
            // Back edge to a type on the current path: a circular derivation. In
            // 1.1 every cycle is invalid; in 1.0 only if some edge around the loop
            // is hard (restriction/list)
            if (IsXsd11)
            {
                hardCycle[0] = true;
                return;
            }
            bool hardInLoop = edgeHard[^1];
            for (int i = stack.Count - 1; i >= 0 && !hardInLoop; i--)
            {
                if (stack[i].Equals(name))
                    break;
                hardInLoop = edgeHard[i - 1];
            }
            if (hardInLoop)
                hardCycle[0] = true;
            return;
        }
        if (state != null && state.Value == 2)
            return;
        EnterNesting();
        try
        {
            visited[name] = (1);
            stack.Add(name);
            Work? w = byName.GetValueOrDefault(name);
            if (w != null)
            {
                List<StDep> deps = SimpleTypeDeps(w.Node);
                // The redefinitions of the type are built right after it, so what
                // they depend on (other than the type they redefine) comes first
                foreach (var r in redefs)
                    if (XsdNodes.IsXS(r.Node, "simpleType") && new XsdName(r.Sd.tns, XsdNodes.DeclName(r.Node)).Equals(name))
                        foreach (var dep in SimpleTypeDeps(r.Node))
                            if (!dep.Name.Equals(name))
                                deps.Add(dep);
                foreach (var dep in deps)
                {
                    edgeHard.Add((dep.Hard));
                    VisitSimpleType(dep.Name, byName, redefs, visited, stack, edgeHard, order, hardCycle);
                    edgeHard.RemoveLast();
                }
                order.Add(w);
            }
            stack.RemoveLast();
            visited[name] = (2);
        }
        finally
        {
            LeaveNesting();
        }
    }

    /// <summary>
    /// Depth-first visit of the named attribute groups for the build order:
    /// every attribute group referenced by a direct xs:attributeGroup child of a
    /// definition is appended to <code>aOrder</code> before the definition, as a
    /// group flattens the uses of the groups it references. Names that are not
    /// pending definitions are ignored, and a name already visited is skipped,
    /// which also ends a cycle.
    /// </summary>
    private void VisitAttrGroup(XsdName name, Dictionary<XsdName, Work> byName, List<Work> redefs, HashSet<XsdName> visited, List<Work> order)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!visited.Add(name))
            return;
        EnterNesting();
        try
        {
            Work? w = byName.GetValueOrDefault(name);
            if (w != null)
            {
                // The redefinitions of the group are built right after it, so the
                // groups they refer to come first too
                List<IXdmNode> defs = [w.Node];
                foreach (var r in redefs)
                    if (XsdNodes.IsXS(r.Node, "attributeGroup") && new XsdName(r.Sd.tns, XsdNodes.DeclName(r.Node)).Equals(name))
                        defs.Add(r.Node);
                foreach (var def in defs)
                    foreach (var child in XsdNodes.Children(def))
                        if (XsdNodes.IsXS(child, "attributeGroup"))
                        {
                            string? @ref = XsdNodes.Attr(child, "ref");
                            if (@ref != null)
                                VisitAttrGroup(XsdNodes.ResolveQName(child, @ref), byName, redefs, visited, order);
                        }
                order.Add(w);
            }
        }
        finally
        {
            LeaveNesting();
        }
    }

    /// <summary>
    /// The base type a complex type definition names: the <code>base</code> of
    /// the first xs:restriction or xs:extension below xs:simpleContent, else
    /// below xs:complexContent.
    /// </summary>
    private static XsdName? ComplexTypeBase(IXdmNode node)
    {
        foreach (var kind in new string[] { "simpleContent", "complexContent" })
        {
            IXdmNode? content = XsdNodes.FirstXSChild(node, kind);
            if (content != null)
                foreach (var derivText in new string[] { "restriction", "extension" })
                {
                    IXdmNode? deriv = XsdNodes.FirstXSChild(content, derivText);
                    if (deriv != null)
                    {
                        string? @base = XsdNodes.Attr(deriv, "base");
                        if (@base != null)
                            return XsdNodes.ResolveQName(deriv, @base);
                    }
                }
        }
        return null;
    }

    /// <summary>
    /// Append a top-level complex type definition to the build order, after the
    /// top-level complex type it derives from (recursively), because parsing a
    /// derived body reads the compiled content type of its base. A definition is
    /// emitted only once; a base that is not a pending top-level complex type is
    /// ignored. Nesting is bounded by .enterNesting().
    /// </summary>
    private void EmitComplexType(int indexCount, List<Work> complexW, List<Work> redefs, Dictionary<XsdName, int> index, bool[] emitted, List<Work> order)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (emitted[indexCount])
            return;
        emitted[indexCount] = true;
        EnterNesting();
        try
        {
            Work w = complexW[indexCount];
            List<XsdName> bases = new();
            XsdName? @base = ComplexTypeBase(w.Node);
            if (@base != null)
                bases.Add(@base);
            // The redefinitions of the type are built right after it, so their
            // bases come first too
            XsdName name = new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node));
            foreach (var r in redefs)
                if (XsdNodes.IsXS(r.Node, "complexType") && new XsdName(r.Sd.tns, XsdNodes.DeclName(r.Node)).Equals(name))
                {
                    XsdName? redefBase = ComplexTypeBase(r.Node);
                    if (redefBase != null)
                        bases.Add(redefBase);
                }
            foreach (var b in bases)
            {
                int? j = index.Get(b);
                if (j != null && j.Value != indexCount)
                    EmitComplexType(j.Value, complexW, redefs, index, emitted, order);
            }
            order.Add(w);
        }
        finally
        {
            LeaveNesting();
        }
    }

    /// <summary>
    /// The expanded name of a top-level named component: its <code>name</code> in
    /// the target namespace of its document.
    /// </summary>
    private XsdName Named(XsdSchemaDocument sd, IXdmNode child)
    {
        string name = XsdNodes.DeclName(child);
        if (!XsdLexHelper.IsNCName(name))
            throw Invalid("", "invalid xs:" + XsdNodes.LocalName(child) + " name " + XsdLexHelper.Quote(name));
        return new XsdName(sd.tns, name);
    }

    internal bool IsXsd10 => this.version == XsdVersion.V10;

    internal bool IsXsd11 => this.version == XsdVersion.V11;


    internal static XsdInvalidException Invalid(string code, string message)
    {
        return XsdInvalidException.Invalid(code, message);
    }

    /// <summary>Enter one level of component nesting.</summary>
    internal void EnterNesting()
    {
        if (++this.nesting > MaxNesting)
        {
            this.nesting--;
            throw new XsdUnsupportedException("schema components are nested deeper than " + MaxNesting + " levels");
        }
    }

    /// <summary>Leave one level of component nesting entered by .enterNesting().</summary>
    internal void LeaveNesting()
    {
        this.nesting--;
    }

    /// <summary>Parse a schema document.</summary>
    internal static IXdmNode ParseDocument(XsdSchemaSource source, string what)
    {
        try
        {
            return source.Parse();
        }
        catch (System.Xml.XmlException ex)
        {
            throw Invalid("", what + " not well-formed: " + ex.Message);
        }
    }

    internal static bool IsSchemaElement(IXdmNode? element)
    {
        return XsdNodes.IsXS(element, "schema");
    }

    /// <summary>
    /// go-xslt <code>docsOf</code>: the xs:annotation/xs:documentation children of
    /// a component's element; empty unless documentation is kept.
    /// </summary>
    internal List<XsdDocumentation> DocsOf(IXdmNode? node)
    {
        List<XsdDocumentation> ret = new();
        if (!this.keepDocs || node == null)
            return ret;
        foreach (var ann in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXS(ann, "annotation"))
                continue;
            foreach (var doc in XsdNodes.Children(ann))
            {
                if (!XsdNodes.IsXS(doc, "documentation"))
                    continue;
                string? lang = XsdNodes.AttrNS(doc, XsdConstants.NsXml, "lang");
                ret.Add(new XsdDocumentation(lang == null ? "" : JavaText.Strip(lang), XsdNodes.AttrOrEmpty(doc, "source"), JavaText.Strip(doc.StringValue)));
            }
        }
        return ret;
    }

    /// <summary>go-xslt <code>setDoc</code>: switch the namespace context to a document.</summary>
    internal void SetDoc(XsdSchemaDocument sd)
    {
        this.curDoc = sd;
        this.tns = sd.tns;
        this.elementQualified = sd.elemQualified;
        this.attributeQualified = sd.attrQualified;
        this.finalDefault = sd.finalDefault;
        this.blockDefault = sd.blockDefault;
        this.imports = sd.imports;
    }

    /// <summary>
    /// go-xslt <code>reachableNS</code>: whether a reference in the current
    /// document may resolve into a namespace (its own, an imported one, or the
    /// XSD/XML/XSI namespaces).
    /// </summary>
    internal bool ReachableNS(string ns)
    {
        if (ns.Equals(this.tns) ||
            XsdConstants.NsXs.Equals(ns) ||
            XsdConstants.NsXml.Equals(ns) ||
            XsdConstants.NsXsi.Equals(ns))
            return true;
        return this.imports.Contains(ns);
    }

    /// <summary>
    /// go-xslt <code>withinRedefine</code>: whether a node lies inside an
    /// xs:redefine element.
    /// </summary>
    internal static bool WithinRedefine(IXdmNode node)
    {
        for (IXdmNode? p = node.Parent; p != null; p = p.Parent)
        {
            if (XsdNodes.IsXS(p, "redefine"))
                return true;
            if (XsdNodes.IsXS(p, "schema"))
                return false;
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>builtinList</code>: the built-in list types xs:NMTOKENS,
    /// xs:IDREFS and xs:ENTITIES (a list of the item type with minLength 1).
    /// </summary>
    internal static XsdSimpleType? BuiltinList(string local)
    {
        AtomicType item;
        switch (local)
        {
            case "NMTOKENS":
                item = AtomicType.NmToken;
                break;
            case "IDREFS":
                item = AtomicType.IdRef;
                break;
            case "ENTITIES":
                item = AtomicType.Entity;
                break;
            default:
                return null;
        }
        XsdSimpleType ret = new XsdSimpleType(new XsdName(XsdConstants.NsXs, local));
        ret.variety = XsdVariety.List;
        ret.item = XsdSimpleType.Builtin(item);
        ret.facets.minLength = 1;
        ret.facets.hasMinLength = true;
        return ret;
    }

    /// <summary>go-xslt <code>builtinAtom</code>: the built-in atomic type of a local name.</summary>
    internal static AtomicType? BuiltinAtom(string local)
    {
        switch (local)
        {
            case "anySimpleType":
            case "anyAtomicType":
                return AtomicType.AnyAtomicType;
            case "anyType":
                return null;
            default:
                return AtomicType.GetFromLocalName(local);
        }
    }

    /// <summary>
    /// The built-in simple type of a local name in the XML Schema namespace, as a
    /// reference in a schema of the version resolves it: the 1.1-only types do
    /// not exist in 1.0.
    /// </summary>
    internal static XsdSimpleType? BuiltinSimpleType(string local, XsdVersion version)
    {
        if (version == XsdVersion.V10 && IsXsd11OnlyBuiltin(local))
            return null;
        if ("error".Equals(local))
            return XsdSimpleType.Error;
        XsdSimpleType? list = BuiltinList(local);
        if (list != null)
            return list;
        AtomicType? atom = BuiltinAtom(local);
        if (atom == null)
            return null;
        XsdSimpleType ret = XsdSimpleType.Builtin(atom.Value);
        if (atom == AtomicType.DateTimeStamp)
        {
            // dateTimeStamp carries {explicitTimezone: required, fixed}
            ret.facets.explicitTZ = "required";
            ret.facets.@fixed.Add("explicitTimezone");
        }
        return ret;
    }

    internal static bool IsXsd11OnlyBuiltin(string local)
    {
        return Xsd11OnlyBuiltin.Contains(local);
    }

    /// <summary>go-xslt <code>resolveType</code>.</summary>
    internal IXsdType ResolveType(IXdmNode node, string qName)
    {
        XsdName n = XsdNodes.ResolveQName(node, qName);
        if (XsdConstants.NsXs.Equals(n.Space))
        {
            if (IsXsd10 && IsXsd11OnlyBuiltin(n.Local))
                throw Invalid("src-resolve", "xs:" + n.Local + " is an XSD 1.1 type");
            XsdSimpleType? builtin = BuiltinSimpleType(n.Local, this.version);
            if (builtin != null)
                return builtin;
            if ("anyType".Equals(n.Local))
                return XsdComplexType.AnyType();
            // The XSD namespace is not closed to user declarations: the schema for
            // schemas declares a handful of global simple types in it
            IXsdType? declared = this.schema!.types.Get(n);
            if (declared != null)
                return declared;
            throw Invalid("src-resolve", "unknown built-in type xs:" + n.Local);
        }
        if (WithinRedefine(node))
        {
            IXsdType? orig = this.redefineType.GetValueOrDefault(n);
            if (orig != null)
                return orig;
        }
        IXsdType? type = this.schema!.types.Get(n);
        if (type != null)
        {
            if (!ReachableNS(n.Space))
                throw Invalid("src-resolve", "type " + n + " is in a namespace this schema does not import");
            return type;
        }
        throw Invalid("", "unresolved type " + n);
    }

    /// <summary>
    /// go-xslt <code>resolveTypeTolerant</code>: .resolveType that maps a
    /// clean "no such component" miss to XsdSimpleType.ABSENT (XSD 1.0
    /// missing sub-components). Never for the XSD namespace or an unreachable
    /// namespace.
    /// </summary>
    internal IXsdType ResolveTypeTolerant(IXdmNode node, string qName)
    {
        try
        {
            return ResolveType(node, qName);
        }
        catch (XsdInvalidException)
        {
            if (!IsXsd10)
                throw;
            XsdName n = XsdNodes.ResolveQName(node, qName);
            if (!this.schema!.types.ContainsKey(n) &&
                !XsdConstants.NsXs.Equals(n.Space) &&
                ReachableNS(n.Space) &&
                XsdLexHelper.ValidQNameLexical(JavaText.Strip(qName)))
                return XsdSimpleType.Absent;
            throw;
        }
    }

    /// <summary>go-xslt <code>resolveSimpleType</code>.</summary>
    internal XsdSimpleType ResolveSimpleType(IXdmNode node, string qName)
    {
        IXsdType type = ResolveType(node, qName);
        if (type is XsdSimpleType st)
            return st;
        throw Invalid("", "expected a simple type, got complex " + qName);
    }

    /// <summary>
    /// go-xslt <code>checkValueConstraint</code>: a fixed/default value on the
    /// node must be a valid value of the type.
    /// </summary>
    internal void CheckValueConstraint(IXsdType? type, IXdmNode node)
    {
        string? v = XsdNodes.Attr(node, "fixed");
        if (v == null)
            v = XsdNodes.Attr(node, "default")!;
        if (v == null)
            return;
        XsdSimpleType? st = null;
        if (type is XsdSimpleType simple)
            st = simple;
        else
            if (type is XsdComplexType ct)
            {
                if (ct.kind == XsdContentKind.Simple)
                    st = ct.simpleType;
                else
                    if (ct.kind == XsdContentKind.ElementOnly || ct.kind == XsdContentKind.Empty)
                    {
                        // A value constraint supplies character content, which element-only
                        // content has nowhere to put
                        throw Invalid("cos-valid-default.2.1", "a value constraint requires simple or mixed content");
                    }
            }
        if (st == null || st == XsdSimpleType.Absent)
            return;
        // An ID is unique per document, so an ID-typed declaration cannot have a
        // value constraint (XSD 1.1 dropped the rule)
        if (IsXsd10 && st.ResolvePrim() == AtomicType.Id)
            throw Invalid("a-props-correct.3", "an ID-typed declaration must not have a value constraint");
        try
        {
            // With the namespaces of the declaration, for QName values
            XsdSimpleTypeValidator.ValidateIn(st, v, node, this.version);
        }
        catch (XsdInvalidException ex)
        {
            throw Invalid("", "value constraint " +
                XsdLexHelper.Quote(v) +
                " is not valid for the type: " +
                ex.Error.Message);
        }
    }

    /// <summary>
    /// go-xslt <code>checkElementValue</code>: check the value constraint of an
    /// element declaration - at once for a simple type, and once every type is
    /// complete for any other (see ._checkElementValues()), which may be
    /// declared further down.
    /// </summary>
    internal void CheckElementValue(XsdElementDecl decl, IXdmNode node)
    {
        if (decl.type is XsdSimpleType || (!XsdNodes.HasAttr(node, "default") && !XsdNodes.HasAttr(node, "fixed")))
            CheckValueConstraint(decl.type, node);
        else
            this.valuedElements.Add(new ValuedElement(decl, node));
    }

    /// <summary>
    /// go-xslt <code>fillElementCommon</code>: resolve an element's type
    /// (type= | inline | default anyType) and nillable/default/fixed. Used for
    /// global and local elements.
    /// </summary>
    internal void FillElementCommon(XsdElementDecl decl, IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        decl.docs = DocsOf(node);
        decl.msgs = XsdMessages.MessagesOf(node);
        decl.nillable = XsdNodes.AttrIs(node, "nillable", "true");
        string? block = XsdNodes.Attr(node, "block");
        if (block != null)
            decl.blocked = XsdDerivation.ParseBlockSet(block);
        else
            if (this.blockDefault.Length != 0)
                decl.blocked = XsdDerivation.ParseBlockSet(this.blockDefault);
        string? final = XsdNodes.Attr(node, "final");
        if (final != null)
            decl.final = XsdDerivation.ParseBlockSet(final);
        else
            if (this.finalDefault.Length != 0)
                decl.final = XsdDerivation.ParseBlockSet(this.finalDefault);
        string? @default = XsdNodes.Attr(node, "default");
        if (@default != null)
        {
            decl.@default = @default;
            decl.hasDefault = true;
        }
        string? @fixed = XsdNodes.Attr(node, "fixed");
        if (@fixed != null)
        {
            decl.@fixed = @fixed;
            decl.hasFixed = true;
        }
        if (decl.hasDefault || decl.hasFixed)
            decl.valueConstraintScope = XsdNodes.NamespaceScopeOf(node);
        string? typeRef = XsdNodes.Attr(node, "type");
        if (typeRef != null)
        {
            IXsdType type = ResolveTypeTolerant(node, typeRef);
            if (type is XsdSimpleType st && st != XsdSimpleType.Absent)
                this.simpleTypes.CheckNotationUsable(st);
            decl.type = type;
            return;
        }
        IXdmNode? inlineST = XsdNodes.FirstXSChild(node, "simpleType");
        if (inlineST != null)
        {
            XsdSimpleType st = new XsdSimpleType();
            this.simpleTypes.ParseSimpleTypeInto(st, inlineST);
            decl.type = st;
            return;
        }
        IXdmNode? inlineCT = XsdNodes.FirstXSChild(node, "complexType");
        if (inlineCT != null)
        {
            XsdComplexType ct = new XsdComplexType();
            this.components.ParseComplexTypeInto(ct, inlineCT);
            decl.type = ct;
            return;
        }
        // No type: xs:anyType, unless a substitution-group affiliation supplies
        // the head's type later
        decl.type = XsdComplexType.AnyType();
        decl.typeDefaulted = true;
    }

    /// <summary>
    /// go-xslt <code>attributeType</code>: the simple type of an attribute
    /// declaration (type= | inline | xs:anySimpleType).
    /// </summary>
    internal XsdSimpleType AttributeType(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string? typeRef = XsdNodes.Attr(node, "type");
        if (typeRef != null)
        {
            IXsdType type = ResolveTypeTolerant(node, typeRef);
            if (!(type is XsdSimpleType st))
                throw Invalid("", "attribute type must be simple");
            if (st != XsdSimpleType.Absent)
                this.simpleTypes.CheckNotationUsable(st);
            return st;
        }
        IXdmNode? inline = XsdNodes.FirstXSChild(node, "simpleType");
        if (inline != null)
        {
            XsdSimpleType st = new XsdSimpleType();
            this.simpleTypes.ParseSimpleTypeInto(st, inline);
            return st;
        }
        return XsdSimpleType.AnySimpleType();
    }

    /// <summary>
    /// go-xslt <code>cacheSimpleTypes</code>: create the validation cache
    /// (()) of every simple type
    /// reachable from the global components and from every complex type, named
    /// or anonymous, through base types, list items, union members, simple
    /// content, attribute uses, particles, model groups, local element
    /// declarations and type alternatives. Iterative, each component visited
    /// once. The XsdSimpleType.ABSENT and XsdSimpleType.ERROR
    /// sentinels are shared by all schemas and keep no cache. A type that is not
    /// reached keeps none either and is validated by the general path.
    /// </summary>
    private void CreateValidationCaches()
    {
        HashSet<object> seen = new();
        List<object?> stack = new();
        stack.AddRange(this.schema!.types.Values);
        stack.AddRange(this.allCTs);
        foreach (var decl in this.schema.elements.Values)
            stack.Add(decl);
        foreach (var decl in this.schema.attributes.Values)
            stack.Add(decl.type);
        while (stack.Count != 0)
        {
            object? cur = stack.RemoveLast();
            if (cur == null || cur == XsdSimpleType.Absent || cur == XsdSimpleType.Error || !seen.Add(cur))
                continue;
            switch (cur)
            {
                case XsdSimpleType st :
                {
                    st.CreateValidationCache();
                    stack.Add(st.@base!);
                    stack.Add(st.item!);
                    stack.AddRange(st.members);
                }
break;
                case XsdComplexType ct :
                {
                    stack.Add(ct.baseType);
                    stack.Add(ct.simpleType!);
                    foreach (var use in ct.attrUses)
                        if (use.decl != null)
                            stack.Add(use.decl.type);
                    stack.Add(ct.particle!);
                }
break;
                case XsdParticle particle : stack.Add(particle.term);
break;
                case XsdModelGroup group : stack.AddRange(group.particles);
break;
                case XsdElementDecl decl :
                {
                    stack.Add(decl.type!);
                    foreach (var alt in decl.alternatives)
                        stack.Add(alt.type!);
                }
break;
                default :
                {
                    // Wildcards and other terms carry no simple type
                }
break;
            }
        }
    }

    /// <summary>
    /// Record a schema document the compile read from disk in the schema being
    /// compiled (see XsdSchema.isCompiledDocument(String)).
    /// </summary>
    internal void NoteLoadedDocument(string path, byte[] data)
    {
        this.schema!.loadedDocs.TryAdd(path, System.Text.Encoding.Latin1.GetString(data));
    }

    /// <summary>Compile a schema set (go-xslt <code>compile</code>).</summary>
    internal XsdSchema Compile(List<XsdSchemaSource> sources)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (sources.Count == 0)
        {
            // No schema documents: only the built-in components, and whatever the
            // instance's hints or xsi:type name
            XsdSchema ret = Compile([XsdSchemaSource.OfText(EmptySchemaDoc, null)]);
            ret.sourceDocs.Clear();
            return ret;
        }
        XsdSchemaSource primarySource = sources[0];
        IXdmNode? primary = XsdNodes.RootElement(ParseDocument(primarySource, "schema"));
        if (!IsSchemaElement(primary))
            throw Invalid("", "document element is not xs:schema");

        string? baseDir = primarySource.BaseDir;
        this.schema = new XsdSchema(this.version, baseDir, this.fileAccess);
        this.schema.sourceDocs.AddRange(sources);
        SeedXSIAttributes(this.schema);

        // Resolve the include/import graph into a flat list of documents. Seed
        // the visited set with the primary's content
        List<XsdSchemaDocument> collected = new();
        HashSet<string> visited = new();
        visited.Add("c:" + primarySource.ContentKey);
        visited.Add(XsdDocumentCollector.ContentKey(XsdNodes.AttrOrEmpty(primary!, "targetNamespace"), primarySource.ContentKey));
        this.collector.Collect(primary!, baseDir, "", collected, visited, "");
        // Every supplied document contributes components, not just the entry one;
        // documents already reached through the graph are skipped
        for (int i = 1; i < sources.Count; ++i)
        {
            XsdSchemaSource source = sources[i];
            string key = source.ContentKey;
            if (visited.Contains("c:" + key) || visited.Contains("overridden:" + key))
                continue;
            visited.Add("c:" + key);
            IXdmNode extra;
            try
            {
                extra = source.Parse();
            }
            catch (System.Xml.XmlException)
            {
                // A supplementary document we cannot read simply contributes no
                // components
                continue;
            }
            IXdmNode? el = XsdNodes.RootElement(extra);
            if (!IsSchemaElement(el))
                continue;
            visited.Add(XsdDocumentCollector.ContentKey(XsdNodes.AttrOrEmpty(el!, "targetNamespace"), key));
            this.collector.Collect(el!, source.BaseDir, "", collected, visited, "");
        }
        foreach (var sd in collected)
        {
            XsdSchemaForSchemas.ValidateAttrValues(sd.element, this.version);
            XsdSchemaForSchemas.ValidateSchemaAttrs(sd.element, this.version);
        }

        // Pass 1: pre-register named top-level components across all documents
        List<Work> simpleW = new();
        List<Work> complexW = new();
        List<Work> elemW = new();
        List<Work> attrW = new();
        List<Work> groupW = new();
        List<Work> agw = new();
        HashSet<XsdName> notationNames = new();
        foreach (var sd in collected)
            foreach (var child in XsdNodes.Children(sd.element))
            {
                if (!child.IsElement)
                    continue;
                if (!XsdConstants.NsXs.Equals(XsdNodes.NamespaceUri(child)))
                    throw new XsdUnsupportedException("top-level element " + XsdNodes.Describe(child) + " in a foreign namespace");
                string local = XsdNodes.LocalName(child);
                switch (local)
                {
                    case "annotation":
                    case "include":
                    case "import":
                    case "redefine":
                    case "override":
                        // resolved during collect / not modelled
                        break;
                    case "notation":
                    {
                        string name = XsdNodes.DeclName(child);
                        if (!XsdLexHelper.IsNCName(name))
                            throw Invalid("", "xs:notation requires a valid name");
                        if (!XsdNodes.HasAttr(child, "public") && !XsdNodes.HasAttr(child, "system"))
                            throw Invalid("", "xs:notation " + XsdLexHelper.Quote(name) + " requires public or system");
                        XsdName k = new XsdName(sd.tns, name);
                        if (!notationNames.Add(k))
                            throw Invalid("", "duplicate notation " + k);
                        this.notations.Add(k.ToString());
                        break;
                    }
                    case "simpleType":
                    case "complexType":
                    {
                        XsdName k = Named(sd, child);
                        if (this.schema.types.ContainsKey(k))
                            throw Invalid("", "duplicate type definition " + k);
                        if ("simpleType".Equals(local))
                        {
                            this.schema.types[k] = new XsdSimpleType(k);
                            simpleW.Add(new Work(sd, child));
                        }
                        else
                        {
                            this.schema.types[k] = new XsdComplexType(k);
                            complexW.Add(new Work(sd, child));
                        }
                        break;
                    }
                    case "element":
                    {
                        XsdName k = Named(sd, child);
                        if (this.schema.elements.ContainsKey(k))
                            throw Invalid("", "duplicate element declaration " + k);
                        this.schema.elements[k] = new XsdElementDecl(k);
                        elemW.Add(new Work(sd, child));
                        break;
                    }
                    case "attribute":
                    {
                        XsdName k = Named(sd, child);
                        if (XsdConstants.NsXsi.Equals(k.Space))
                            throw Invalid("no-xsi", "an attribute declaration cannot target the XSI namespace");
                        if (this.schema.attributes.ContainsKey(k))
                            throw Invalid("", "duplicate attribute declaration " + k);
                        this.schema.attributes[k] = new XsdAttributeDecl(k);
                        attrW.Add(new Work(sd, child));
                        break;
                    }
                    case "group":
                    {
                        XsdName k = Named(sd, child);
                        if (this.groups.ContainsKey(k))
                            throw Invalid("sch-props-correct.2", "duplicate group definition " + k);
                        this.groups[k] = new XsdModelGroup();
                        groupW.Add(new Work(sd, child));
                        break;
                    }
                    case "attributeGroup":
                    {
                        XsdName k = Named(sd, child);
                        if (this.attrGroups.ContainsKey(k))
                            throw Invalid("sch-props-correct.2", "duplicate attributeGroup definition " + k);
                        this.attrGroups[k] = new XsdAttributeGroup();
                        agw.Add(new Work(sd, child));
                        break;
                    }
                    case "defaultOpenContent":
                        // Per-document default open content (1.1)
                        sd.defaultOpenNode = child;
                        break;
                    default:
                        throw new XsdUnsupportedException("top-level xs:" + local);
                }
            }

        // Collect the xs:redefine redefinitions. Group/attributeGroup ones are
        // applied before complex-type bodies (which flatten references by value),
        // type ones after the originals are built
        List<Work> groupRedefs = new();
        List<Work> typeRedefs = new();
        foreach (var sd in collected)
            foreach (var rd in XsdNodes.Children(sd.element))
            {
                if (!XsdNodes.IsXS(rd, "redefine"))
                    continue;
                foreach (var child in XsdNodes.Children(rd))
                    if (XsdNodes.IsXSElement(child))
                        switch (XsdNodes.LocalName(child))
                        {
                            case "group":
                            case "attributeGroup":
                                groupRedefs.Add(new Work(sd, child));
                                break;
                            case "simpleType":
                            case "complexType":
                                typeRedefs.Add(new Work(sd, child));
                                break;
                            default:
                                break;
                        }
            }

        // Pass 2+: simple types in dependency order (a base is built before the
        // type deriving from it)
        Dictionary<XsdName, Work> simpleByName = new();
        foreach (var w in simpleW)
            simpleByName[new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node))] = w;
        List<Work> simpleOrder = new();
        Dictionary<XsdName, int> simpleVisited = new();
        bool[] hardCycle = { false };
        foreach (var w in simpleW)
            VisitSimpleType(new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node)), simpleByName, typeRedefs, simpleVisited, new(), new(), simpleOrder, hardCycle);
        if (hardCycle[0])
            throw Invalid("", "circular simpleType derivation");
        foreach (var w in simpleOrder)
        {
            SetDoc(w.Sd);
            string name = XsdNodes.DeclName(w.Node);
            if (!(this.schema.types.Get(new XsdName(w.Sd.tns, name)) is XsdSimpleType st))
                throw Invalid("", "conflicting definitions for type " + name);
            this.simpleTypes.ParseSimpleTypeInto(st, w.Node);
            ApplyRedefinitionsOf(typeRedefs, "simpleType", new XsdName(w.Sd.tns, name));
        }
        foreach (var w in attrW)
        {
            SetDoc(w.Sd);
            ParseGlobalAttribute(w.Node);
        }
        foreach (var w in groupW)
        {
            SetDoc(w.Sd);
            XsdModelGroup group = this.components.ParseGroupBody(w.Node);
            this.groups.Get(new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node)))!.AssignFrom(group);
        }
        this.checks.CheckGroupCycles();
        var attrGroupCircle = XsdComponentChecks.CheckAttrGroupCycles(collected, this.version);
        // Attribute groups in dependency order: a group flattens the uses of every
        // attributeGroup it references
        Dictionary<XsdName, Work> aGByName = new();
        foreach (var w in agw)
            aGByName[new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node))] = w;
        List<Work> aGOrder = new();
        HashSet<XsdName> aGVisited = new();
        foreach (var w in agw)
            VisitAttrGroup(new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node)), aGByName, groupRedefs, aGVisited, aGOrder);
        foreach (var w in aGOrder)
        {
            SetDoc(w.Sd);
            XsdAttributeGroup ag = this.components.ParseAttrGroupBody(w.Node);
            XsdName aGName = new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node));
            this.attrGroups.Get(aGName)!.AssignFrom(ag);
            ApplyRedefinitionsOf(groupRedefs, "attributeGroup", aGName);
        }
        // XSD 1.1: groups in a circle have the uses of all groups of the circle
        if (attrGroupCircle != null)
            XsdComponentChecks.CloseAttrGroups(attrGroupCircle, this.attrGroups);
        // src-resolve for xs:schema/@defaultAttributes (1.1)
        foreach (var sd in collected)
        {
            if (!sd.hasDefaultAttrs)
                continue;
            if (!this.attrGroups.ContainsKey(sd.defaultAttrs))
                throw Invalid("src-resolve", "defaultAttributes group " + sd.defaultAttrs + " does not resolve");
            string ns = sd.defaultAttrs.Space;
            if (!ns.Equals(sd.tns) && ns.Length != 0 && !sd.imports.Contains(ns))
                throw Invalid("src-resolve", "defaultAttributes group " +
                    sd.defaultAttrs +
                    " is in a namespace this document does not import");
        }
        // Group/attributeGroup redefinitions now, so complex-type bodies pick up
        // the redefined content
        ApplyRedefinitions(groupRedefs);
        // Complex types in dependency order: a simpleContent/complexContent body
        // reads its base's compiled content type while parsing
        Dictionary<XsdName, int> cTIndex = new();
        for (int i = 0; i < complexW.Count; ++i)
        {
            Work w = complexW[i];
            cTIndex[new XsdName(w.Sd.tns, XsdNodes.DeclName(w.Node))] = (i);
        }
        List<Work> cTOrder = new();
        bool[] emitted = new bool[complexW.Count];
        for (int i = 0; i < complexW.Count; ++i)
            EmitComplexType(i, complexW, typeRedefs, cTIndex, emitted, cTOrder);
        foreach (var w in cTOrder)
        {
            SetDoc(w.Sd);
            string name = XsdNodes.DeclName(w.Node);
            if (!(this.schema.types.Get(new XsdName(w.Sd.tns, name)) is XsdComplexType ct))
                throw Invalid("", "conflicting definitions for type " + name);
            this.components.ParseComplexTypeInto(ct, w.Node);
            ApplyRedefinitionsOf(typeRedefs, "complexType", new XsdName(w.Sd.tns, name));
        }
        foreach (var w in elemW)
        {
            SetDoc(w.Sd);
            ParseGlobalElement(w.Node);
        }
        // Those of no type
        ApplyRedefinitions(typeRedefs);
        BuildSubstitutionGroups();
        CheckSubstGroupCycles();
        InheritSubstGroupTypes();
        this.checks.FillAllWildcardSiblings();
        CheckTypeCycles();
        CheckElementValues();
        CheckIDAttributeUses();
        this.identity.CheckKeyrefs();
        this.checks.CheckAllRestrictions();
        this.checks.CheckSubstitutionGroups();
        this.checks.CheckFinalDerivation();
        this.checks.CheckAttrDerivation();
        // Unique Particle Attribution over every complex type, named and anonymous
        foreach (var ct in this.allCTs)
            XsdUpa.CheckUPA(this.schema, this.schema.EffectiveParticle(ct));
        // e-props-correct.7 (1.1): every type alternative's type, of a global or
        // a local declaration, is xs:error or validly derived from the
        // declaration's own, by no method the declaration blocks
        foreach (var decl in this.alternated)
            foreach (var alt in decl.alternatives)
            {
                // xs:error is validly substitutable for every type
                if (alt.type == XsdSimpleType.Error)
                    continue;
                if (alt.type != null && decl.type != null && !XsdDerivation.DerivesFrom(alt.type, decl.type))
                    throw Invalid("e-props-correct.7", "a type alternative of " + decl.name + " is not derived from its declared type");
                string? method = BlockedMethod(alt.type, decl.type, decl.blocked);
                if (method != null)
                    throw Invalid("e-props-correct.7", "a type alternative of " + decl.name + " is derived by " + method + ", which is blocked");
            }
        // The schema is complete: no component changes after this point
        CreateValidationCaches();
        return this.schema;
    }
}
