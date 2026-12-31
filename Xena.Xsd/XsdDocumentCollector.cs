// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Schema composition (go-xslt <code>imports.go</code>): resolves the
/// include/import/redefine graph starting from a schema element into a flat
/// list of XsdSchemaDocuments, applying conditional inclusion
/// (<code>vc:*</code>) first. Missing files are skipped (an import without a
/// resolvable location is legal); a visited set breaks cycles. Every document is
/// read through the compile's XsdFileAccess.
/// </summary>
sealed class XsdDocumentCollector
{
    /// <summary>The attributes whose names chameleon pre-processing puts into the adopted namespace.</summary>
    private static readonly HashSet<string> ChameleonQnameAttrs = ["ref", "base", "type", "refer", "itemType", "memberTypes", "substitutionGroup", "notQName", "defaultAttributes"];

    private readonly XsdCompiler c;

    /// <summary>The state of one .stripVersioning run: the first vc error.</summary>
    private sealed class VcState
    {
        internal readonly XsdVersion version;
        internal XsdInvalidException? error;

        internal VcState(XsdVersion version)
        {
            this.version = version;
        }

        internal void SetError(XsdInvalidException ex)
        {
            if (this.error == null)
                this.error = ex;
        }
    }

    internal XsdDocumentCollector(XsdCompiler compiler)
    {
        this.c = compiler;
    }

    /// <summary>
    /// A vc version number: <code>vc:minVersion</code> and
    /// <code>vc:maxVersion</code> are typed as xs:decimal (XSD 1.1 Part 1,
    /// 4.2.2), so only the decimal lexical form (optional sign, digits with an
    /// optional fraction) is a number; INF, NaN, exponents and hexadecimal are
    /// not (go-xslt also accepts INF and NaN).
    /// </summary>
    private static double? ParseVcNumber(string s)
    {
        if (System.Text.RegularExpressions.Regex.IsMatch(s, "^(?:[+-]?([0-9]+(\\.[0-9]*)?|\\.[0-9]+))\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        return null;
    }

    /// <summary>
    /// Read the value of <code>vc:minVersion</code> or <code>vc:maxVersion</code>
    /// (XSD 1.1 Part 1, 4.2.2) after stripping leading and trailing whitespace,
    /// with ._parseVcNumber. Under 1.1 a value that is no number records
    /// an "invalid vc:..." schema error in the state (only the first error of a
    /// run is kept); under 1.0 it is silently ignored.
    /// </summary>
    private static double? VcDecimal(VcState state, string value, string attr)
    {
        string v = JavaText.Strip(value);
        double? ret = ParseVcNumber(v);
        if (ret == null && state.version == XsdVersion.V11)
            state.SetError(XsdCompiler.Invalid("", "invalid vc:" + attr + " value " + XsdLexHelper.Quote(v)));
        return ret;
    }

    /// <summary>
    /// Lexical check of a <code>vc:typeAvailable</code>,
    /// <code>vc:typeUnavailable</code>, <code>vc:facetAvailable</code> or
    /// <code>vc:facetUnavailable</code> value, which XSD 1.1 Part 1, 4.2.2 types
    /// as a list of xs:QName. Only under 1.1: the first token that is no lexical
    /// QName, or whose prefix is not declared in scope of the element, records a
    /// schema error in the state and ends the check. Under 1.0 nothing is
    /// checked. The availability decision itself is made by the caller.
    /// </summary>
    private static void VcQNames(VcState state, IXdmNode node, string value, string attr)
    {
        if (state.version != XsdVersion.V11)
            return;
        foreach (var token in XsdLexHelper.XmlFields(value))
        {
            if (!XsdLexHelper.ValidQNameLexical(token))
            {
                state.SetError(XsdCompiler.Invalid("", "invalid QName " + XsdLexHelper.Quote(token) + " in vc:" + attr));
                return;
            }
            int i = token.IndexOf(':');
            if (i >= 0 && XsdNodes.LookupPrefix(node, token[0..i]) == null)
            {
                state.SetError(XsdCompiler.Invalid("", "undeclared prefix " +
                    XsdLexHelper.Quote(token[0..i]) +
                    " in vc:" +
                    attr));
                return;
            }
        }
    }

    /// <summary>Whether an element is retained by its own vc attributes.</summary>
    private static bool KeepElement(VcState state, IXdmNode node)
    {
        double our = state.version == XsdVersion.V11 ? 1.1 : 1.0;
        string? v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "minVersion");
        if (v != null)
        {
            double? f = VcDecimal(state, v, "minVersion");
            if (f != null && our < f.Value.ToDouble())
                return false;
        }
        v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "maxVersion")!;
        if (v != null)
        {
            double? f = VcDecimal(state, v, "maxVersion");
            if (f != null && our >= f.Value.ToDouble())
                return false;
        }
        v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "facetAvailable")!;
        if (v != null)
        {
            VcQNames(state, node, v, "facetAvailable");
            foreach (var facet in XsdLexHelper.XmlFields(v))
                if (!VcFacetSupported(node, facet, state.version))
                    return false;
        }
        v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "facetUnavailable")!;
        if (v != null)
        {
            VcQNames(state, node, v, "facetUnavailable");
            // Retained iff at least one named facet is unsupported
            bool all = true;
            foreach (var facet in XsdLexHelper.XmlFields(v))
                if (!VcFacetSupported(node, facet, state.version))
                {
                    all = false;
                    break;
                }
            if (all)
                return false;
        }
        v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "typeAvailable")!;
        if (v != null)
        {
            VcQNames(state, node, v, "typeAvailable");
            foreach (var type in XsdLexHelper.XmlFields(v))
                if (!VcTypeAvailable(node, type, state.version))
                    return false;
        }
        v = XsdNodes.AttrNS(node, XsdConstants.NsVc, "typeUnavailable")!;
        if (v != null)
        {
            VcQNames(state, node, v, "typeUnavailable");
            // Retained iff at least one named type is unavailable
            bool all = true;
            foreach (var type in XsdLexHelper.XmlFields(v))
                if (!VcTypeAvailable(node, type, state.version))
                {
                    all = false;
                    break;
                }
            if (all)
                return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>redefChildNames</code>: the "kind name" identities of the
    /// components an xs:redefine element redefines.
    /// </summary>
    private static HashSet<string> RedefChildNames(IXdmNode redefine)
    {
        HashSet<string> ret = new();
        foreach (var child in XsdNodes.Children(redefine))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string local = XsdNodes.LocalName(child);
            switch (local)
            {
                case "simpleType":
                case "complexType":
                case "group":
                case "attributeGroup":
                {
                    string? name = XsdNodes.Attr(child, "name");
                    if (name != null)
                        ret.Add(local + " " + XsdWhiteSpace.CollapseText(name));
                    break;
                }
                default:
                    break;
            }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>directiveTnsOK</code>: the namespace-consistency rules
    /// between an include/redefine/override/import directive and the
    /// targetNamespace of the document it resolves to.
    /// </summary>
    private static void DirectiveTnsOK(IXdmNode directive, string ownTns, string subTns)
    {
        switch (XsdNodes.LocalName(directive))
        {
            case "include":
            case "redefine":
            case "override":
                // The referenced schema must share this document's target namespace
                // or have none (chameleon)
                if (subTns.Length != 0 && !subTns.Equals(ownTns))
                    throw XsdCompiler.Invalid("", "included schema namespace " +
                        XsdLexHelper.Quote(subTns) +
                        " does not match " +
                        XsdLexHelper.Quote(ownTns));
                break;
            case "import":
            {
                // The import's namespace must equal the imported document's target
                // namespace (both absent means no-namespace components)
                string impNs = XsdNodes.AttrOrEmpty(directive, "namespace");
                if (!subTns.Equals(impNs))
                    throw XsdCompiler.Invalid("", "imported schema namespace " +
                        XsdLexHelper.Quote(subTns) +
                        " does not match import namespace " +
                        XsdLexHelper.Quote(impNs));
                break;
            }
            default:
                break;
        }
    }

    /// <summary>
    /// src-redefine.2 for indirect cycles: documents redefining each other, at any
    /// distance (a circle of three documents and more as well as one of two). An
    /// iterative walk of the redefine edges from the redefined document; each
    /// document is visited once.
    /// </summary>
    private void CheckRedefineCycle(string selfPath, string path)
    {
        HashSet<string> seen = new();
        seen.Add(path);
        List<string> stack = new();
        stack.Add(path);
        while (stack.Count != 0)
        {
            string cur = stack.RemoveLast();
            List<string>? next = this.c.redefineEdges.GetValueOrDefault(cur);
            if (next != null)
                foreach (var nextText in next)
                {
                    if (nextText.Equals(selfPath))
                        throw XsdCompiler.Invalid("src-redefine.2", "circular xs:redefine between schema documents");
                    if (seen.Add(nextText))
                        stack.Add(nextText);
                }
        }
    }

    /// <summary>
    /// go-xslt <code>collectOverride</code>: load the target of an xs:override
    /// carrying component children, apply the override transformation, and
    /// collect the rewritten document. The dedup keys carry the override's
    /// signature: the same path under a different override is a fresh
    /// collection, while the merge fixpoint in override cycles terminates because
    /// a repeated (path, signature) pair is skipped.
    /// </summary>
    private void CollectOverride(IXdmNode @override, XsdSchemaDocument sd, string path, string loc, List<XsdSchemaDocument> @out, HashSet<string> visited)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string signature = XsdOverride.Signature(@override);
        string pathText = path.ToString();
        if (!visited.Add("ov:" + pathText + "\u0000" + sd.tns + "\u0000" + signature))
            return;
        byte[]? data = this.c.fileAccess.ReadFile(path);
        if (data == null)
        {
            // Unresolvable location: components simply unavailable
            return;
        }
        this.c.NoteLoadedDocument(path, data);
        XsdSchemaSource source = XsdSchemaSource.OfBytes(data, path, Path.GetDirectoryName(path));
        IXdmNode? sub = XsdNodes.RootElement(XsdCompiler.ParseDocument(source, "overridden schema " + loc));
        if (!XsdCompiler.IsSchemaElement(sub))
            throw XsdCompiler.Invalid("", "overridden " + loc + " is not a schema");
        string subTns = XsdNodes.AttrOrEmpty(sub!, "targetNamespace");
        this.c.tnsByPath.TryAdd(pathText, subTns);
        DirectiveTnsOK(@override, sd.tns, subTns);
        string content = System.Text.Encoding.Latin1.GetString(data);
        // A document without a target namespace is overridden once per namespace
        string ovKey = "ovc:" + signature + "\u0000" + content;
        if (!visited.Add(subTns.Length == 0 ? sd.tns + "\u0000" + ovKey : ovKey))
            return;
        // Mark the original content as consumed by the override: a supplementary
        // document handed to the compiler that is also an override target
        // contributes only its transformed self, never its plain components
        visited.Add("overridden:" + content);
        // Chameleon pre-processing before the override: its children are not of
        // the overridden document
        if (sd.tns.Length != 0)
            AdoptNamespace(sub!, sd.tns);
        IXdmNode transformed = XsdOverride.Apply(sub!, @override);
        int mark = @out.Count;
        this.c.EnterNesting();
        try
        {
            CollectImpl(transformed, Path.GetDirectoryName(path), pathText, @out, visited, sd.tns);
        }
        finally
        {
            this.c.LeaveNesting();
        }
        // QName references inside the transplanted override children must also
        // reach the namespaces the overriding document imports (W3C bug 17574)
        if (@out.Count > mark)
            @out[mark].imports.UnionWith(sd.imports);
    }

    /// <summary>
    /// The mark in the visited set that the components of a schema document text
    /// were collected with a target namespace.
    /// </summary>
    internal static string ContentKey(string tns, string content)
    {
        return "c:" + tns + "\u0000" + content;
    }

    /// <summary>
    /// go-xslt <code>adoptNamespace</code>: make a schema document without a
    /// target namespace one with the target namespace of the document that
    /// includes, redefines or overrides it - chameleon pre-processing (XSD 1.1
    /// Part 1, F.1; 1.0 4.2.1 clause 3.2). References to components without a
    /// namespace name one in the adopted namespace from here on, for every kind of
    /// reference; values of type QName, such as those of an enumeration, are left
    /// alone.
    /// </summary>
    internal static void AdoptNamespace(IXdmNode element, string namespaceUri)
    {
        if (XsdNodes.HasAttr(element, "targetNamespace"))
            return;
        // A prefix not in use, bound to the adopted namespace
        OrderedDictionary<string, string> scope = XsdNodes.InScopeNamespaces(element);
        string prefix = "p";
        for (int n = 0; scope.ContainsKey(prefix); n++)
            prefix = "p" + n;
        element.AddAttribute(IXdmNode.CreateAttribute(new XdmQName("targetNamespace"), namespaceUri));
        element.DeclareNamespace(prefix, namespaceUri);
        List<IXdmNode> stack = new();
        stack.Add(element);
        while (stack.Count != 0)
        {
            IXdmNode cur = stack.RemoveLast();
            if (!XsdNodes.IsXSElement(cur) || "annotation".Equals(XsdNodes.LocalName(cur)))
                continue;
            foreach (var attr in XsdNodes.Attributes(cur))
            {
                if (XsdNodes.NamespaceUri(attr).Length != 0 || !ChameleonQnameAttrs.Contains(XsdNodes.LocalName(attr)))
                    continue;
                // An unprefixed name means no namespace only without a default namespace
                string? @default = XsdNodes.LookupPrefix(cur, "");
                if (@default != null && @default.Length != 0)
                    continue;
                StringBuilder sb = new StringBuilder();
                foreach (var token in XsdLexHelper.XmlFields(attr.Value!))
                {
                    if (sb.Length > 0)
                        sb.Append(' ');
                    if (XsdLexHelper.IsNCName(token))
                        sb.Append(prefix).Append(':');
                    sb.Append(token);
                }
                attr.SetValue(sb.ToString());
            }
            foreach (var child in XsdNodes.Children(cur))
                if (child.IsElement)
                    stack.Add(child);
        }
    }

    /// <summary>
    /// Collect one schema document and, depth first, every document its
    /// include/import/redefine/override directives reach (XSD 1.1 Part 1, 4.2.3
    /// to 4.2.6).
    /// 
    /// First the conditional-inclusion pass (.stripVersioning) runs on
    /// the element; if the schema element itself is excluded, nothing is
    /// collected and no directive is followed. Otherwise a
    /// XsdSchemaDocument is appended to <code>aOut</code> (before the
    /// documents it reaches) carrying elementFormDefault, attributeFormDefault,
    /// the target namespace (or, for a chameleon include, the adopted
    /// <code>sAdoptNs</code>), the imported namespaces, finalDefault,
    /// blockDefault and, under 1.1 only, defaultAttributes.
    /// 
    /// Then each directive child is handled in order:
    /// <ul>
    /// <li>xs:import: no <code>namespace</code> without a target namespace
    /// (src-import.1.2), an empty <code>namespace</code> (no clause of its own,
    /// reported without a code) and the document's own target namespace
    /// (src-import.1.1) are schema errors.</li>
    /// <li>A missing <code>schemaLocation</code> is an error except for an
    /// import; an import without location, any directive while the base
    /// directory is unknown, and a location that is no local file are
    /// skipped.</li>
    /// <li>Under 1.1 an xs:override is checked for distinct component names
    /// and, if it has component children, handed to
    /// ._collectOverride; a childless one is followed like an
    /// include. Under 1.0 xs:override is treated like an include.</li>
    /// <li>xs:redefine: a redefine of the own document is an error
    /// (src-redefine.1 in this code); the redefine edge and the redefined
    /// component names are recorded on the compiler and an indirect cycle is
    /// rejected by ._checkRedefineCycle.</li>
    /// <li>A path already collected through another directive is not read
    /// again: a redefine of it is an error, otherwise only the namespace rules
    /// of ._directiveTnsOK are applied.</li>
    /// <li>Otherwise the file is read (unreadable: skipped), parsed, must have
    /// xs:schema as root, has its target namespace cached by path and checked by
    /// ._directiveTnsOK. A document whose bytes equal an already
    /// collected one is skipped; for a redefine this is a src-redefine.2 error
    /// if both redefine arcs name the same component. Else the document is
    /// collected recursively (one nesting level deeper), an include, redefine
    /// or override passing this document's target namespace for chameleon
    /// adoption and an import passing none.</li>
    /// </ul>
    /// </summary>
    private void CollectImpl(IXdmNode element, string? baseDir, string selfPath, List<XsdSchemaDocument> @out, HashSet<string> visited, string adoptNs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (adoptNs.Length != 0)
            AdoptNamespace(element, adoptNs);
        if (!StripVersioning(element, this.c.version))
        {
            // The document element itself is vc-excluded: the document contributes
            // no components, and its includes/imports are never followed
            return;
        }
        XsdSchemaDocument sd = new XsdSchemaDocument(element, baseDir);
        sd.elemQualified = XsdNodes.AttrIs(element, "elementFormDefault", "qualified");
        sd.attrQualified = XsdNodes.AttrIs(element, "attributeFormDefault", "qualified");
        string? tns = XsdNodes.Attr(element, "targetNamespace");
        if (tns != null)
        {
            if (tns.Length == 0)
                throw XsdCompiler.Invalid("", "targetNamespace must not be the empty string");
            sd.tns = tns;
        }
        foreach (var child in XsdNodes.Children(element))
            if (XsdNodes.IsXS(child, "import"))
                sd.imports.Add(XsdNodes.AttrOrEmpty(child, "namespace"));
        sd.finalDefault = XsdNodes.AttrOrEmpty(element, "finalDefault");
        sd.blockDefault = XsdNodes.AttrOrEmpty(element, "blockDefault");
        string? defaultAttrs = XsdNodes.Attr(element, "defaultAttributes");
        if (defaultAttrs != null && this.c.IsXsd11)
        {
            sd.defaultAttrs = XsdNodes.ResolveQName(element, defaultAttrs);
            sd.hasDefaultAttrs = true;
        }
        @out.Add(sd);

        foreach (var child in XsdNodes.Children(element))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string kind = XsdNodes.LocalName(child);
            if (!"include".Equals(kind) && !"import".Equals(kind) && !"redefine".Equals(kind) && !"override".Equals(kind))
                continue;
            if ("import".Equals(kind))
            {
                // src-import: an import without namespace needs a target namespace
                string? ns = XsdNodes.Attr(child, "namespace");
                if (ns == null && sd.tns.Length == 0)
                    throw XsdCompiler.Invalid("src-import.1.2", "import without a namespace requires a targetNamespace");
                if (ns != null && ns.Length == 0)
                    throw XsdCompiler.Invalid("src-import.1", "xs:import namespace must not be the empty string");
                if (ns != null && ns.Equals(sd.tns))
                    throw XsdCompiler.Invalid("src-import.1.1", "a schema may not import its own target namespace " + XsdLexHelper.Quote(ns));
            }
            string? loc = XsdNodes.Attr(child, "schemaLocation");
            if (loc == null && !"import".Equals(kind))
                throw XsdCompiler.Invalid("", "xs:" + kind + " requires a schemaLocation");
            if (loc == null || baseDir == null)
            {
                // Import with no location: components simply unavailable
                continue;
            }
            string? path = XsdFileAccess.ResolveLocation(baseDir, loc);
            if (path == null)
            {
                // Not a local file: never fetched, like a missing file
                continue;
            }
            string pathText = path.ToString();
            if ("override".Equals(kind) && this.c.IsXsd11)
            {
                // src-override: distinct {kind, name} among one override's children
                XsdOverride.CheckUniqueness(child);
                // An override with component children goes through the 4.2.5
                // transformation; a childless one keeps the include-like path below.
                // 1.0 never sees xs:override semantics
                if (XsdOverride.Components(child).Count != 0)
                {
                    CollectOverride(child, sd, path, loc, @out, visited);
                    continue;
                }
            }
            if ("redefine".Equals(kind))
            {
                if (pathText.Equals(selfPath))
                    throw XsdCompiler.Invalid("src-redefine.1", "xs:redefine targets its own schema document");
                this.c.redefineEdges.ComputeIfAbsent(selfPath, k => new()).Add(pathText);
                // Remember which components this directive redefines in the target
                this.c.redefTargets.ComputeIfAbsent(pathText, k => new())
                                                        .UnionWith(RedefChildNames(child));
                CheckRedefineCycle(selfPath, pathText);
            }
            // The namespace the components of the reached document get here: a
            // document without one of its own is another schema document for each
            // namespace it is included into (1.1 section 4.2.3 clause 2.3), and for
            // an import, which leaves it as it is
            bool adopts = !"import".Equals(kind);
            string? cachedTns = this.c.tnsByPath.GetValueOrDefault(pathText);
            if (cachedTns != null &&
                (cachedTns.Length != 0 || visited.Contains(pathText + "\u0000" + (adopts ? sd.tns : ""))))
            {
                // Already collected via another route: the namespace rules still
                // apply, and a redefine of it is circular or conflicting
                if ("redefine".Equals(kind))
                    throw XsdCompiler.Invalid("src-redefine.2", "xs:redefine targets an already-collected schema document");
                DirectiveTnsOK(child, sd.tns, cachedTns);
                continue;
            }
            if (!visited.Add(pathText) && cachedTns == null)
            {
                // It could not be read
                continue;
            }
            byte[]? data = this.c.fileAccess.ReadFile(path);
            if (data == null)
            {
                // Unresolvable location: skip
                continue;
            }
            this.c.NoteLoadedDocument(path, data);
            XsdSchemaSource source = XsdSchemaSource.OfBytes(data, path, Path.GetDirectoryName(path));
            IXdmNode? sub = XsdNodes.RootElement(XsdCompiler.ParseDocument(source, "included schema " + loc));
            if (!XsdCompiler.IsSchemaElement(sub))
                throw XsdCompiler.Invalid("", "included " + loc + " is not a schema");
            string subTns = XsdNodes.AttrOrEmpty(sub!, "targetNamespace");
            this.c.tnsByPath[pathText] = subTns;
            DirectiveTnsOK(child, sd.tns, subTns);
            // Dedupe by content too: a cyclic import resolving back to an already
            // collected document must not be collected twice. A redefine resolving
            // back here is an error when both arcs redefine the same component
            string adopted = adopts && subTns.Length == 0 ? sd.tns : subTns;
            visited.Add(pathText + "\u0000" + adopted);
            string content = System.Text.Encoding.Latin1.GetString(data);
            string contentKey = ContentKey(adopted, content);
            if (visited.Contains(contentKey))
            {
                if ("redefine".Equals(kind))
                {
                    HashSet<string>? ownTargets = this.c.redefTargets.GetValueOrDefault(selfPath);
                    if (ownTargets != null)
                        foreach (var comp in RedefChildNames(child))
                            if (ownTargets.Contains(comp))
                                throw XsdCompiler.Invalid("src-redefine.2", "mutual xs:redefine of the same component " + comp);
                }
                continue;
            }
            visited.Add("c:" + content);
            visited.Add(contentKey);
            // An include/redefine of a no-namespace schema adopts this document's
            // target namespace (chameleon); an import keeps its own
            string subAdopt = adopts ? sd.tns : "";
            this.c.EnterNesting();
            try
            {
                CollectImpl(sub!, Path.GetDirectoryName(path), pathText, @out, visited, subAdopt);
            }
            finally
            {
                this.c.LeaveNesting();
            }
        }
    }

    /// <summary>
    /// The local name of a QName token of a vc attribute if it is in the XML
    /// Schema namespace: the prefix (or, without one, the default namespace) is
    /// resolved in scope of the element carrying the attribute.
    /// </summary>
    private static string? XsLocalName(IXdmNode node, string qName)
    {
        int i = qName.IndexOf(':');
        string? ns = XsdNodes.LookupPrefix(node, i < 0 ? "" : qName[0..i]);
        if (!XsdConstants.NsXs.Equals(ns))
            return null;
        return qName[(i + 1)..];
    }

    /// <summary>
    /// go-xslt <code>vcFacetSupported</code>: whether this processor supports the
    /// facet with the expanded name (XSD 1.1 Part 1, 4.2.2: the expanded name of
    /// the element applying the facet). The name must be in the XML Schema
    /// namespace. The twelve XSD 1.0 facets are supported at both versions,
    /// assertion and explicitTimezone only at 1.1, any other name at neither.
    /// </summary>
    internal static bool VcFacetSupported(IXdmNode node, string qName, XsdVersion version)
    {
        string? local = XsLocalName(node, qName);
        if (local == null)
            return false;
        switch (local)
        {
            case "length":
            case "minLength":
            case "maxLength":
            case "pattern":
            case "enumeration":
            case "whiteSpace":
            case "totalDigits":
            case "fractionDigits":
            case "minInclusive":
            case "maxInclusive":
            case "minExclusive":
            case "maxExclusive":
                return true;
            case "assertion":
            case "explicitTimezone":
                return version == XsdVersion.V11;
            default:
                return false;
        }
    }

    /// <summary>
    /// go-xslt <code>vcTypeAvailable</code>: whether the type with the expanded
    /// name is automatically known at the version (XSD 1.1 Part 1, 4.2.2). Only
    /// built-in types in the XML Schema namespace are known, xs:precisionDecimal
    /// not (the processor does not provide it). The XSD 1.1-only
    /// built-ins and xs:anyAtomicType exist only at 1.1; xs:anyType,
    /// xs:anySimpleType, NMTOKENS, IDREFS, ENTITIES and every name known as an
    /// atomic type exist at both versions.
    /// </summary>
    internal static bool VcTypeAvailable(IXdmNode node, string qName, XsdVersion version)
    {
        string? local = XsLocalName(node, qName);
        if (local == null)
            return false;
        // xs:precisionDecimal is no type of XSD 1.1 Datatypes (only of a Working
        // Group Note), and this processor does not provide it
        if ("precisionDecimal".Equals(local))
            return false;
        if (XsdCompiler.IsXsd11OnlyBuiltin(local))
            return version == XsdVersion.V11;
        switch (local)
        {
            case "anyAtomicType":
                return version == XsdVersion.V11;
            case "anyType":
            case "anySimpleType":
            case "NMTOKENS":
            case "IDREFS":
            case "ENTITIES":
                return true;
            default:
                return AtomicType.GetFromLocalName(local) != null;
        }
    }

    /// <summary>
    /// go-xslt <code>stripVersioning</code>: remove, in place, every descendant
    /// element excluded by its <code>vc:minVersion</code>/<code>vc:maxVersion</code>
    /// (and the facet/type availability attributes) for the processor version.
    /// Under 1.1 a lexically invalid vc attribute value is a schema error.
    /// </summary>
    internal static bool StripVersioning(IXdmNode root, XsdVersion version)
    {
        VcState state = new VcState(version);
        bool rootKept = KeepElement(state, root);
        if (rootKept)
        {
            // Iterative walk: decide each child element, descend into the kept ones
            List<IXdmNode> stack = new();
            stack.Add(root);
            while (stack.Count != 0)
            {
                IXdmNode cur = stack.RemoveLast();
                List<IXdmNode> kept = new();
                foreach (var child in XsdNodes.Children(cur))
                {
                    if (!child.IsElement)
                        continue;
                    if (KeepElement(state, child))
                        kept.Add(child);
                    else
                        cur.RemoveChild(child);
                }
                for (int i = kept.Count - 1; i >= 0; i--)
                    stack.Add(kept[i]);
            }
        }
        if (state.error != null)
            throw state.error;
        return rootKept;
    }

    /// <summary>
    /// go-xslt <code>collect</code>: collect the schema document of the element
    /// and, recursively, every document its include/import/redefine/override
    /// directives reach, as described at ._collect.
    /// </summary>
    internal void Collect(IXdmNode element, string? baseDir, string selfPath, List<XsdSchemaDocument> @out, HashSet<string> visited, string adoptNs)
    {
        CollectImpl(element, baseDir, selfPath, @out, visited, adoptNs);
    }
}
