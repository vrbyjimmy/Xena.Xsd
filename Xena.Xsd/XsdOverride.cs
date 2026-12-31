// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// xs:override (XSD 1.1 4.2.5), implemented as the override transformation of
/// the specification (go-xslt <code>override.go</code>): the overridden document
/// is rewritten - matching top-level components replaced, xs:include rewritten
/// to an xs:override carrying the override's children, nested xs:override
/// merged (replace matching, keep the rest, append unmatched), xs:redefine
/// children replaced in place, xs:import kept verbatim - and the rewritten
/// document is then collected as usual. Unmatched override children are
/// discarded at the schema level.
/// </summary>
sealed class XsdOverride
{
    private static readonly XsdOverride Instance = new XsdOverride();

    private XsdOverride()
    {}

    /// <summary>
    /// One pending step of the iterative copy in ._cloneTree: the source
    /// node still to be copied and the already created copy it is appended to.
    /// </summary>
    private sealed record CloneStep(IXdmNode Src, IXdmNode DstParent)
    {}


    private static string CollapsedName(IXdmNode node)
    {
        string? name = XsdNodes.Attr(node, "name");
        return name == null ? "" : XsdWhiteSpace.CollapseText(name);
    }

    /// <summary>
    /// Copy one node without its children: an element with its name, declared
    /// namespaces and attributes, or a text, comment or processing instruction
    /// node with its value. An element, comment or processing instruction copy
    /// keeps the location of the source; attribute and text copies report the
    /// location of the element they are added to.
    /// </summary>
    private static IXdmNode? CloneShallow(IXdmNode src)
    {
        IXdmNode ret;
        switch (src.Kind)
        {
            case XdmNodeKind.Element:
            {
                ret = IXdmNode.CreateElement(src.Name!);
                foreach (var entry in src.DeclaredNamespaces)
                    ret.DeclareNamespace(entry.Key, entry.Value);
                foreach (var attr in src.GetAllAttributes())
                {
                    // The copy reports the location of its element
                    ret.AddAttribute(IXdmNode.CreateAttribute(attr.Name!, attr.Value!));
                }
                break;
            }
            case XdmNodeKind.Text:
                // The copy is appended to a copied element, whose location it reports
                return IXdmNode.CreateText(src.Value!);
            case XdmNodeKind.Comment:
                ret = IXdmNode.CreateComment(src.Value!);
                break;
            case XdmNodeKind.ProcessingInstruction:
                ret = IXdmNode.CreateProcessingInstruction(src.Name!.LocalName, src.Value!);
                break;
            default:
                return null;
        }
        ret.SetLocation(src.Line, src.Column);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>cloneSchemaTree</code>: a deep copy of an element
    /// (attributes, namespace declarations, children). Iterative, as the depth is
    /// input-controlled.
    /// </summary>
    private static IXdmNode? CloneTree(IXdmNode src)
    {
        IXdmNode? ret = CloneShallow(src);
        if (ret == null)
            return null;
        Stack<CloneStep> stack = new();
        for (int i = src.ChildCount - 1; i >= 0; --i)
            stack.Push(new CloneStep(src.GetChildAtIndex(i), ret));
        while (stack.Count != 0)
        {
            CloneStep step = stack.Pop();
            IXdmNode? copy = CloneShallow(step.Src);
            if (copy == null)
                continue;
            step.DstParent.AppendChild(copy);
            for (int i = step.Src.ChildCount - 1; i >= 0; --i)
                stack.Push(new CloneStep(step.Src.GetChildAtIndex(i), copy));
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>transplantClone</code>: clone a node for insertion into
    /// another document, materialising its in-scope namespace bindings on the
    /// clone so that QName attribute values keep resolving with the overriding
    /// document's prefixes (and never fall through to the host document's).
    /// </summary>
    private static IXdmNode TransplantClone(IXdmNode src)
    {
        IXdmNode? ret = CloneTree(src);
        IReadOnlyDictionary<string, string> declared = ret!.DeclaredNamespaces;
        OrderedDictionary<string, string> inScope = src.GetInScopeNamespaces();
        // Pin "no default namespace" against the host's default
        if (!inScope.ContainsKey(""))
            inScope[""] = "";
        foreach (var entry in inScope)
            if (!"xml".Equals(entry.Key) && !declared.ContainsKey(entry.Key))
                ret.DeclareNamespace(entry.Key, entry.Value);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>ovMatch</code>: the override component matching a node by
    /// {kind, name} - the same element name and a whitespace-collapsed equal
    /// <code>@name</code>.
    /// </summary>
    private static IXdmNode? Match(List<IXdmNode> comps, IXdmNode node)
    {
        if (!XsdNodes.IsXSElement(node) || !XsdNodes.HasAttr(node, "name"))
            return null;
        string name = CollapsedName(node);
        string local = XsdNodes.LocalName(node);
        foreach (var comp in comps)
            if (XsdNodes.LocalName(comp).Equals(local) && CollapsedName(comp).Equals(name))
                return comp;
        return null;
    }

    /// <summary>
    /// Create the empty xs:override element that replaces an xs:include or a
    /// nested xs:override of the overridden document, carrying over its
    /// <code>schemaLocation</code> (if any) and its location.
    /// </summary>
    private static IXdmNode NewOverride(IXdmNode from)
    {
        IXdmNode ret = IXdmNode.CreateElement(new XdmQName(XsdConstants.NsXs, "override"));
        ret.SetLocation(from.Line, from.Column);
        string? loc = XsdNodes.Attr(from, "schemaLocation");
        if (loc != null)
            ret.AddAttribute(IXdmNode.CreateAttribute(new XdmQName("schemaLocation"), loc));
        return ret;
    }

    /// <summary>
    /// Append the fingerprint of a subtree for .signature: for an element
    /// its namespace, local name and its attributes (namespace, local name and
    /// value) sorted, followed by the fingerprints of its children in
    /// parentheses; for a text node its stripped value if not empty. Comments
    /// and processing instructions contribute nothing. Recurses over the depth of
    /// the subtree, at most XsdCompiler.MAX_NESTING levels.
    /// </summary>
    private static void SignatureRecursive(StringBuilder sb, IXdmNode node, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > XsdCompiler.MaxNesting)
            throw new XsdUnsupportedException("xs:override children are nested deeper than " + XsdCompiler.MaxNesting + " levels");
        switch (node.Kind)
        {
            case XdmNodeKind.Text:
            {
                string value = JavaText.Strip(node.Value!);
                if (value.Length != 0)
                    sb.Append("t:").Append(value).Append('\u0001');
                break;
            }
            case XdmNodeKind.Element:
            {
                sb.Append("e:").Append(XsdNodes.NamespaceUri(node)).Append('|').Append(XsdNodes.LocalName(node));
                List<string> attrs = new();
                foreach (var attr in node.GetAllAttributes())
                    attrs.Add(XsdNodes.NamespaceUri(attr) + "|" + XsdNodes.LocalName(attr) + "=" + attr.Value);
                attrs.Sort(StringComparer.Ordinal);
                foreach (var attrText in attrs)
                    sb.Append('\u0001').Append(attrText);
                sb.Append('(');
                for (int i = 0; i < node.ChildCount; ++i)
                    SignatureRecursive(sb, node.GetChildAtIndex(i), depth + 1);
                sb.Append(')');
                break;
            }
            default:
                break;
        }
    }

    /// <summary>
    /// go-xslt <code>overrideComponents</code>: the component children of an
    /// xs:override element (the XSD element children carrying <code>@name</code>,
    /// annotations excluded).
    /// </summary>
    internal static List<IXdmNode> Components(IXdmNode @override)
    {
        List<IXdmNode> ret = new();
        foreach (var child in XsdNodes.Children(@override))
            if (XsdNodes.IsXSElement(child) &&
                XsdNodes.HasAttr(child, "name") &&
                !"annotation".Equals(XsdNodes.LocalName(child)))
                ret.Add(child);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>checkOverrideUniqueness</code> (src-override): the {kind,
    /// name} identities of one override's children must be distinct.
    /// </summary>
    internal static void CheckUniqueness(IXdmNode @override)
    {
        HashSet<string> seen = new();
        foreach (var child in Components(@override))
            if (!seen.Add(XsdNodes.LocalName(child) + " " + CollapsedName(child)))
                throw XsdCompiler.Invalid("src-override", "duplicate " +
                    XsdNodes.LocalName(child) +
                    " " +
                    XsdLexHelper.Quote(XsdNodes.AttrOrEmpty(child, "name")) +
                    " in one xs:override");
    }

    /// <summary>
    /// go-xslt <code>ovSignature</code>: an order-insensitive fingerprint of an
    /// override's element children, used to key the collection dedup.
    /// </summary>
    internal static string Signature(IXdmNode @override)
    {
        List<string> parts = new();
        foreach (var child in XsdNodes.Children(@override))
            if (child.Kind == XdmNodeKind.Element)
            {
                StringBuilder sb = new StringBuilder();
                SignatureRecursive(sb, child, 0);
                parts.Add(sb.ToString());
            }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("\u0002", parts);
    }

    /// <summary>
    /// go-xslt <code>applyOverride</code>: the 4.2.5-transformed deep copy of an
    /// xs:schema element under an xs:override element.
    /// </summary>
    internal static IXdmNode Apply(IXdmNode target, IXdmNode @override)
    {
        List<IXdmNode> comps = Components(@override);
        IXdmNode? ret = CloneShallow(target);
        foreach (var child in XsdNodes.Children(target))
        {
            if (!XsdNodes.IsXSElement(child))
            {
                IXdmNode? copy = CloneTree(child);
                if (copy != null)
                    ret!.AppendChild(copy);
                continue;
            }
            switch (XsdNodes.LocalName(child))
            {
                case "import":
                    ret!.AppendChild(CloneTree(child)!);
                    break;
                case "include":
                {
                    // An include becomes an override carrying all of the override's
                    // children
                    IXdmNode @new = NewOverride(child);
                    foreach (var oc in XsdNodes.Children(@override))
                        if (oc.Kind == XdmNodeKind.Element)
                            @new.AppendChild(TransplantClone(oc));
                    ret!.AppendChild(@new);
                    break;
                }
                case "override":
                {
                    // Merge: replace matching children, keep the rest, then append the
                    // override components matching none of the original children
                    IXdmNode @new = NewOverride(child);
                    foreach (var sub in XsdNodes.Children(child))
                    {
                        IXdmNode? match = Match(comps, sub);
                        IXdmNode? copy = match != null ? TransplantClone(match) : CloneTree(sub);
                        if (copy != null)
                            @new.AppendChild(copy);
                    }
                    List<IXdmNode> ownComps = Components(child);
                    foreach (var comp in comps)
                        if (Match(ownComps, comp) == null)
                            @new.AppendChild(TransplantClone(comp));
                    ret!.AppendChild(@new);
                    break;
                }
                case "redefine":
                {
                    // Children replaced in place, nothing appended
                    IXdmNode? @new = CloneShallow(child);
                    foreach (var sub in XsdNodes.Children(child))
                    {
                        IXdmNode? match = Match(comps, sub);
                        IXdmNode? copy = match != null ? TransplantClone(match) : CloneTree(sub);
                        if (copy != null)
                            @new!.AppendChild(copy);
                    }
                    ret!.AppendChild(@new!);
                    break;
                }
                default:
                {
                    IXdmNode? match = Match(comps, child);
                    ret!.AppendChild(match != null ? TransplantClone(match) : CloneTree(child)!);
                    break;
                }
            }
        }
        IXdmNode doc = IXdmNode.CreateDocument();
        doc.AppendChild(ret!);
        return ret!;
    }
}
