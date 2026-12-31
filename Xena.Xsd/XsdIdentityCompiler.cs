// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Ops;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The compile-time half of identity constraints (go-xslt
/// <code>identity.go</code>: <code>parseIdentityConstraints</code>,
/// <code>checkKeyrefs</code>, the restricted XPath grammar of Part 1 section
/// 3.11.6; <code>xsd11.go</code>: <code>resolveXPathDefaultNamespace</code>).
/// The evaluation on instances is phase V5 (XsdIdentityValidator).
/// </summary>
sealed class XsdIdentityCompiler
{
    private readonly XsdCompiler c;

    internal XsdIdentityCompiler(XsdCompiler compiler)
    {
        this.c = compiler;
    }

    private static bool IsXPathWS(char c)
    {
        return c == ' ' || c == '\t' || c == '\r' || c == '\n';
    }

    private static bool IsNameTestChar(char c)
    {
        return c == '*' || c == '_' || c == '-' || c == '.' || char.IsLetterOrDigit(c) || c > 0x7f;
    }

    private static bool ContainsWS(string s)
    {
        for (int i = 0; i < s.Length; i++)
            if (IsXPathWS(s[i]))
                return true;
        return false;
    }

    /// <summary>go-xslt <code>validIdentityNameTest</code>: <code>*</code>, an NCName or a QName with a bound prefix.</summary>
    private static bool ValidNameTest(string s, IXdmNode node)
    {
        if ("*".Equals(s))
            return true;
        if (ContainsWS(s))
            return false;
        int i = s.IndexOf(':');
        if (i >= 0)
        {
            string prefix = s[0..i];
            string local = s[(i + 1)..];
            if (!XsdLexical.IsNCName(prefix))
                return false;
            if (XsdNodes.LookupPrefix(node, prefix) == null)
                return false;
            return "*".Equals(local) || XsdLexical.IsNCName(local);
        }
        return XsdLexical.IsNCName(s);
    }

    /// <summary>
    /// go-xslt <code>validIdentityStep</code>: '.', a name test (optionally with a
    /// <code>child::</code> axis) or, as a field's last step only, an attribute
    /// step.
    /// </summary>
    private static bool ValidStep(string s, bool field, bool last, IXdmNode node)
    {
        if (s.Length == 0)
            return false;
        if (s.StartsWith("@", StringComparison.Ordinal))
            return field && last && ValidNameTest(JavaText.Strip(s[1..]), node);
        int axisCount = s.IndexOf("::", StringComparison.Ordinal);
        if (axisCount >= 0)
        {
            string axisText = JavaText.Strip(s[0..axisCount]);
            string rest = JavaText.Strip(s[(axisCount + 2)..]);
            switch (axisText)
            {
                case "child":
                    return ValidNameTest(rest, node);
                case "attribute":
                    return field && last && ValidNameTest(rest, node);
                default:
                    return false;
            }
        }
        if (".".Equals(s))
            return true;
        return ValidNameTest(s, node);
    }

    /// <summary>go-xslt <code>validIdentityPath</code>.</summary>
    private static bool ValidPath(string path, bool field, IXdmNode node)
    {
        if (path.Length == 0)
            return false;
        string p = path.StartsWith(".//", StringComparison.Ordinal) ? path[3..] : path;
        if (p.Length == 0 || p.StartsWith("/", StringComparison.Ordinal) || p.Contains("//"))
            return false;
        string[] segs = p.Split('/');
        for (int i = 0; i < segs.Length; i++)
            if (!ValidStep(JavaText.Strip(segs[i]), field, i == segs.Length - 1, node))
                return false;
        return true;
    }

    /// <summary>
    /// Compile a selector or field with the namespaces in scope at the schema
    /// element. go-xslt keeps the parsed expression unresolved; here names are
    /// resolved at compile time, so the namespaces go into the static context.
    /// </summary>
    private static CompiledXPath CompileImpl(string expr, OrderedDictionary<string, string> ns, string defaultNS)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        StaticContext sc = new StaticContext();
        foreach (var entry in ns)
            if (entry.Key.Length != 0)
                sc.DeclareNamespace(entry.Key, entry.Value);
        sc.SetDefaultElementNamespace(defaultNS);
        try
        {
            return XPathCompiler.Compile(expr, sc);
        }
        catch (XPathException ex)
        {
            throw new XsdUnsupportedException("identity-constraint XPath " +
                XsdLexHelper.Quote(expr) +
                " cannot be compiled: " +
                ex.Message, ex);
        }
    }

    /// <summary>
    /// go-xslt <code>validateIdentityXPath</code>: a selector or field against
    /// the restricted XPath subset of identity constraints (XSD 1.1 Structures
    /// 3.11.6.2 Selector Value OK and 3.11.6.3 Fields Value OK).
    /// 
    /// First a single <code>:</code> with whitespace on either side is rejected
    /// (a QName cannot be split; <code>::</code> is exempt), and so is whitespace
    /// between two name tests or steps (<code>a b</code>). Then all whitespace
    /// is removed and the expression is split at <code>|</code>; every
    /// alternative must be a path of the form <code>(.//)? Step ('/' Step)*</code>
    /// where a step is <code>.</code>, a name test (<code>*</code>,
    /// <code>p:*</code>, an NCName or a QName whose prefix is bound at
    /// <code>aNode</code>), optionally with <code>child::</code>, and, for a
    /// field's last step only, <code>@</code> or <code>attribute::</code> with a
    /// name test. An empty alternative, a leading <code>/</code> and any other
    /// <code>//</code> are rejected.
    /// </summary>
    internal static void ValidateIdentityXPath(string expr, bool field, IXdmNode node)
    {
        // A QName admits no internal whitespace: a single ':' adjacent to
        // whitespace splits a QName across tokens
        int len = expr.Length;
        for (int i = 0; i < len; i++)
        {
            if (expr[i] != ':')
                continue;
            if ((i > 0 && expr[i - 1] == ':') || (i + 1 < len && expr[i + 1] == ':'))
                continue;
            if ((i > 0 && IsXPathWS(expr[i - 1])) || (i + 1 < len && IsXPathWS(expr[i + 1])))
                throw XsdCompiler.Invalid("", "invalid xpath " + XsdLexHelper.Quote(expr) + ": whitespace inside a QName");
        }
        // Whitespace between two name tests (or steps) separates tokens that no
        // production of the subset puts side by side: "a b" is no path
        int prev = -1;
        for (int i = 0; i < len; i++)
        {
            char c = expr[i];
            if (IsXPathWS(c))
                continue;
            if (prev >= 0 && prev < i - 1 && IsNameTestChar(expr[prev]) && IsNameTestChar(c))
                throw XsdCompiler.Invalid("", "invalid xpath " + XsdLexHelper.Quote(expr) + ": two adjacent name tests");
            prev = i;
        }
        // No token of this grammar contains whitespace: drop it
        string collapsed = string.Join("", XsdLexHelper.XmlFields(expr));
        foreach (var path in collapsed.Split('|'))
            if (!ValidPath(path, field, node))
                throw XsdCompiler.Invalid("", "invalid " + (field ? "field" : "selector") + " xpath " + XsdLexHelper.Quote(collapsed));
    }

    /// <summary>
    /// go-xslt <code>resolveXPathDefaultNS</code>: the {default namespace} of the
    /// XPath expression of a host element (XSD 1.1 Structures 3.13.2): the
    /// <code>xpathDefaultNamespace</code> attribute of the host element, or else
    /// that of its xs:schema ancestor.
    /// 
    /// <code>##local</code> and no attribute at all give the empty string (no
    /// namespace), <code>##targetNamespace</code> the target namespace of the
    /// schema document being compiled, <code>##defaultNamespace</code> the
    /// default namespace in scope at the host element (empty if none), any
    /// other value its whitespace-stripped self. go-xslt takes the default
    /// namespace in scope at the element carrying the attribute instead.
    /// </summary>
    internal string ResolveXPathDefaultNamespace(IXdmNode node)
    {
        string? raw = XsdNodes.Attr(node, "xpathDefaultNamespace");
        if (raw == null)
            for (IXdmNode? n = node.Parent; n != null && n.IsElement; n = n.Parent)
                if (XsdNodes.IsXS(n, "schema"))
                {
                    raw = XsdNodes.Attr(n, "xpathDefaultNamespace")!;
                    break;
                }
        if (raw == null)
            return "";
        switch (JavaText.Strip(raw))
        {
            case "##local":
                return "";
            case "##targetNamespace":
                return this.c.tns;
            case "##defaultNamespace":
            {
                string? ns = XsdNodes.LookupPrefix(node, "");
                return ns == null ? "" : ns;
            }
            default:
                return JavaText.Strip(raw);
        }
    }

    /// <summary>
    /// go-xslt <code>parseIdentityConstraints</code>: the xs:key, xs:keyref and
    /// xs:unique children of an element declaration.
    /// 
    /// A child with <code>@ref</code> (XSD 1.1 only, else
    /// src-identity-constraint) may have neither <code>@name</code> nor
    /// <code>@refer</code> nor any child other than xs:annotation (all
    /// src-identity-constraint); it becomes a pending reference registered
    /// with the compiler and resolved by .checkKeyrefs. Any other child
    /// needs an NCName <code>@name</code> (named in the target namespace), an
    /// xs:selector and at least one xs:field; the selector and each field are
    /// checked with .validateIdentityXPath, get their effective
    /// xpathDefaultNamespace and are compiled with the namespaces in scope at
    /// their own element. A keyref's <code>@refer</code> must be in a
    /// namespace this document can reach (src-resolve). Each non-reference
    /// constraint is also added to the compiler's list of all constraints.
    /// </summary>
    internal List<XsdIdentityConstraint> ParseIdentityConstraints(IXdmNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdIdentityConstraint> ret = new();
        foreach (var child in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXSElement(child))
                continue;
            string kind = XsdNodes.LocalName(child);
            if (!"key".Equals(kind) && !"keyref".Equals(kind) && !"unique".Equals(kind))
                continue;
            string? @ref = XsdNodes.Attr(child, "ref");
            if (@ref != null)
            {
                // XSD 1.1: an identity constraint may reference another definition
                // of the same kind (resolved in checkKeyrefs)
                if (this.c.IsXsd10)
                    throw XsdCompiler.Invalid("src-identity-constraint", "identity-constraint @ref is an XSD 1.1 feature");
                if (XsdNodes.HasAttr(child, "name"))
                    throw XsdCompiler.Invalid("src-identity-constraint", "@name and @ref are mutually exclusive on xs:" + kind);
                if (XsdNodes.HasAttr(child, "refer"))
                    throw XsdCompiler.Invalid("src-identity-constraint", "@refer is not allowed together with @ref");
                foreach (var sub in XsdNodes.Children(child))
                    if (sub.IsElement && !XsdNodes.IsXS(sub, "annotation"))
                        throw XsdCompiler.Invalid("src-identity-constraint", "an xs:" + kind + " with @ref admits only an annotation child");
                XsdIdentityConstraint ic2 = new XsdIdentityConstraint(kind);
                ic2.refName = XsdNodes.ResolveQName(child, @ref);
                ic2.refPending = true;
                ret.Add(ic2);
                this.c.iCRefs.Add(ic2);
                continue;
            }
            XsdIdentityConstraint ic = new XsdIdentityConstraint(kind);
            ic.ns = XsdNodes.InScopeNamespaces(child);
            string name = XsdNodes.DeclName(child);
            if (!XsdLexHelper.IsNCName(name))
                throw XsdCompiler.Invalid("", "invalid identity-constraint name " + XsdLexHelper.Quote(name));
            ic.name = new XsdName(this.c.tns, name);
            if ("keyref".Equals(kind))
            {
                string? refer = XsdNodes.Attr(child, "refer");
                if (refer != null)
                {
                    ic.refer = XsdNodes.ResolveQName(child, refer);
                    // src-resolve: @refer may only reach a namespace this document imports
                    if (!this.c.ReachableNS(ic.refer.Space))
                        throw XsdCompiler.Invalid("src-resolve", "keyref @refer " + ic.refer + " is in a namespace this schema does not import");
                }
            }
            IXdmNode? sel = XsdNodes.FirstXSChild(child, "selector");
            if (sel == null)
                throw XsdCompiler.Invalid("", "identity constraint without a selector");
            string selector = XsdNodes.AttrOrEmpty(sel, "xpath");
            ValidateIdentityXPath(selector, false, sel);
            ic.selNS = ResolveXPathDefaultNamespace(sel);
            ic.selector = CompileImpl(selector, XsdNodes.InScopeNamespaces(sel), ic.selNS);
            ic.selectorPath = XsdIdentityPath.Parse(selector, sel, ic.selNS)!;
            ic.selectorSrc = selector;
            foreach (var field in XsdNodes.Children(child))
            {
                if (!XsdNodes.IsXS(field, "field"))
                    continue;
                string fieldExpr = XsdNodes.AttrOrEmpty(field, "xpath");
                ValidateIdentityXPath(fieldExpr, true, field);
                string fieldNS = ResolveXPathDefaultNamespace(field);
                ic.fields.Add(CompileImpl(fieldExpr, XsdNodes.InScopeNamespaces(field), fieldNS));
                ic.fieldPaths.Add(XsdIdentityPath.Parse(fieldExpr, field, fieldNS)!);
                ic.fieldRaw.Add(JavaText.Strip(fieldExpr));
                ic.fieldSrc.Add(fieldExpr);
                ic.fieldNS.Add(fieldNS);
            }
            if (ic.fields.Count == 0)
                throw XsdCompiler.Invalid("", "identity constraint without a field");
            ret.Add(ic);
            this.c.allICs.Add(ic);
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>checkKeyrefs</code>: identity-constraint names are unique,
    /// XSD 1.1 @ref uses resolve, a keyref's @refer names a key or unique with as
    /// many fields.
    /// 
    /// Runs once after all schema documents are parsed, over every identity
    /// constraint of the schema (the only check of their name uniqueness). A
    /// second constraint of the same name is sch-props-correct.2 in XSD 1.1,
    /// whose clause 2 lists the identity-constraint definitions, and
    /// c-props-correct.1 in XSD 1.0, whose sch-props-correct.2 does not (the
    /// names share one symbol space, section 2.5, part of the property
    /// tableau). A pending
    /// <code>@ref</code> that names no constraint is src-resolve, one naming a
    /// constraint of another kind is c-props-correct; otherwise the referenced
    /// definition is copied into it. A keyref whose <code>@refer</code> names no
    /// constraint is src-resolve, one naming a keyref c-props-correct.1 (the
    /// {referenced key} is a key or unique), and one naming a key/unique with a
    /// different number of fields c-props-correct.2.
    /// </summary>
    internal void CheckKeyrefs()
    {
        Dictionary<XsdName, XsdIdentityConstraint> byName = new();
        foreach (var ic in this.c.allICs)
        {
            XsdIdentityConstraint? prev = byName.Get(ic.name);
            if (prev != null && prev != ic)
                throw XsdCompiler.Invalid(this.c.IsXsd11 ? "sch-props-correct.2" : "c-props-correct.1", "duplicate identity constraint " + ic.name);
            byName[ic.name] = ic;
        }
        // Resolve 1.1 @ref uses: the referenced definition is copied in
        foreach (var ic in this.c.iCRefs)
        {
            if (!ic.refPending)
                continue;
            XsdIdentityConstraint? @ref = byName.GetValueOrDefault(ic.refName);
            if (@ref == null)
                throw XsdCompiler.Invalid("src-resolve", "identity constraint " + ic.refName + " does not resolve");
            if (!@ref.kind.Equals(ic.kind))
                throw XsdCompiler.Invalid("c-props-correct", "xs:" + ic.kind + " @ref must name a " + ic.kind + " (got " + @ref.kind + ")");
            ic.AssignFrom(@ref);
        }
        foreach (var ic in this.c.allICs)
        {
            if (!"keyref".Equals(ic.kind) || ic.refer.IsZero)
                continue;
            XsdIdentityConstraint? @ref = byName.GetValueOrDefault(ic.refer);
            if (@ref == null)
                throw XsdCompiler.Invalid("src-resolve", "keyref " + ic.name + " refers to " + ic.refer + ", which does not resolve");
            if ("keyref".Equals(@ref.kind))
                throw XsdCompiler.Invalid("c-props-correct.1", "keyref " + ic.name + " refers to " + ic.refer + ", which is not a key or unique");
            if (@ref.fields.Count != ic.fields.Count)
                throw XsdCompiler.Invalid("c-props-correct.2", "keyref " +
                    ic.name +
                    " has " +
                    ic.fields.Count +
                    " fields but " +
                    ic.refer +
                    " has " +
                    @ref.fields.Count);
        }
    }
}
