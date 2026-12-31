// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Helpers over the IXdmNode tree of a schema document (the go-xslt
/// <code>xmltree</code> accessors the loader uses).
/// </summary>
sealed class XsdNodes
{
    private static readonly XsdNodes Instance = new XsdNodes();

    private XsdNodes()
    {}

    internal static bool IsXSElement(IXdmNode? node)
    {
        return node != null && node.IsElement && XsdConstants.NsXs.Equals(node.Name!.NamespaceUri);
    }

    internal static bool IsXS(IXdmNode? node, string local)
    {
        return IsXSElement(node) && local.Equals(node!.Name!.LocalName);
    }


    internal static string LocalName(IXdmNode node)
    {
        return node.Name!.LocalName;
    }


    internal static string NamespaceUri(IXdmNode node)
    {
        return node.Name!.NamespaceUri;
    }



    internal static List<IXdmNode> Children(IXdmNode node)
    {
        return node.GetAllChildren();
    }



    internal static List<IXdmNode> Attributes(IXdmNode node)
    {
        return node.GetAllAttributes();
    }


    internal static IXdmNode? FirstXSChild(IXdmNode node, string local)
    {
        int count = node.ChildCount;
        for (int i = 0; i < count; ++i)
        {
            IXdmNode child = node.GetChildAtIndex(i);
            if (IsXS(child, local))
                return child;
        }
        return null;
    }


    internal static string? Attr(IXdmNode node, string local)
    {
        IXdmNode? attr = node.GetAttribute(null, local);
        return attr == null ? null : attr.Value;
    }


    internal static string AttrOrEmpty(IXdmNode node, string local)
    {
        string? ret = Attr(node, local);
        return ret == null ? "" : ret;
    }

    internal static bool HasAttr(IXdmNode node, string local)
    {
        return node.GetAttribute(null, local) != null;
    }


    internal static string? AttrNS(IXdmNode node, string namespaceUri, string local)
    {
        IXdmNode? attr = node.GetAttribute(namespaceUri, local);
        return attr == null ? null : attr.Value;
    }

    /// <summary>
    /// go-xslt <code>attrIs</code>: compare the raw attribute value; for
    /// <code>true</code> also <code>1</code> matches.
    /// </summary>
    internal static bool AttrIs(IXdmNode node, string name, string want)
    {
        string v = AttrOrEmpty(node, name);
        if ("true".Equals(want))
            return "true".Equals(v) || "1".Equals(v);
        return want.Equals(v);
    }

    /// <summary>
    /// go-xslt <code>boolAttrTrue</code>: an xs:boolean attribute read with
    /// whitespace collapse.
    /// </summary>
    internal static bool BoolAttrTrue(IXdmNode node, string name)
    {
        string? v = Attr(node, name);
        if (v == null)
            return false;
        string s = XsdWhiteSpace.CollapseText(v);
        return "true".Equals(s) || "1".Equals(s);
    }

    /// <summary>Resolve a prefix against the in-scope namespaces of a node.</summary>
    internal static string? LookupPrefix(IXdmNode node, string prefix)
    {
        return node.LookupNamespaceUri(prefix);
    }

    /// <summary>
    /// go-xslt <code>resolveQName</code>: expand a lexical QName against the
    /// namespaces in scope at the node; an unbound prefix maps to no namespace.
    /// </summary>
    internal static XsdName ResolveQName(IXdmNode node, string qName)
    {
        string q = JavaText.Strip(qName);
        int i = q.IndexOf(':');
        if (i >= 0)
        {
            string? ns2 = LookupPrefix(node, q[0..i]);
            return new XsdName(ns2 == null ? "" : ns2, q[(i + 1)..]);
        }
        string? ns = LookupPrefix(node, "");
        return new XsdName(ns == null ? "" : ns, q);
    }

    /// <summary>
    /// go-xslt <code>nsScope</code>: an element of its own with the namespaces in
    /// scope at a node declared on it, which reads QNames as the node would once
    /// the schema document is gone.
    /// </summary>
    internal static IXdmNode NamespaceScopeOf(IXdmNode node)
    {
        IXdmNode ret = IXdmNode.CreateElement(new XdmQName("scope"));
        foreach (var entry in node.GetInScopeNamespaces() )
            if (!"xml".Equals(entry.Key))
                ret.DeclareNamespace(entry.Key, entry.Value);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>declName</code>: a declaration's <code>@name</code> with the
    /// whiteSpace facet of xs:NCName (collapse) applied.
    /// </summary>
    internal static string DeclName(IXdmNode node)
    {
        return XsdWhiteSpace.CollapseText(AttrOrEmpty(node, "name"));
    }



    internal static OrderedDictionary<string, string> InScopeNamespaces(IXdmNode node)
    {
        return node.GetInScopeNamespaces();
    }


    internal static IXdmNode? RootElement(IXdmNode node)
    {
        if (node.IsElement)
            return node;
        int count = node.ChildCount;
        for (int i = 0; i < count; ++i)
        {
            IXdmNode child = node.GetChildAtIndex(i);
            if (child.IsElement)
                return child;
        }
        return null;
    }

    internal static bool IsTopLevelParent(IXdmNode? parent)
    {
        return IsXS(parent, "schema") || IsXS(parent, "redefine") || IsXS(parent, "override");
    }


    internal static string Describe(IXdmNode node)
    {
        return node.Name == null ? node.Kind.ToString() : node.Name.LexicalName;
    }

    /// <summary>
    /// Copy one node without its children: name, value, location, namespace
    /// declarations, base URI, document URI, entities and the type properties.
    /// Attributes are copied by the caller, children by the walk of
    /// Wrapper).
    /// </summary>
    private static IXdmNode CopyNodeShallow(IXdmNode src)
    {
        IXdmNode ret;
        switch (src.Kind)
        {
            case XdmNodeKind.Document:
                ret = IXdmNode.CreateDocument();
                ret.DocumentUri = src.DocumentUri;
                foreach (var name in src.GetAllUnparsedEntityNames())
                {
                    var iDs = src.GetUnparsedEntity(name);
                    ret.AddUnparsedEntity(name, iDs![0]!, iDs[1]);
                }
                foreach (var name in src.GetAllParsedEntityNames())
                    ret.AddParsedEntityName(name);
                break;
            case XdmNodeKind.Element:
                // The copy keeps the location of its original in its own fields
                ret = IXdmNode.CreateElement(src.Name!, src.Line, src.Column);
                if (src.HasDeclaredNamespaces)
                    foreach (var entry in src.DeclaredNamespaces)
                        ret.DeclareNamespace(entry.Key, entry.Value);
                ret.IsNilled = src.IsNilled;
                break;
            case XdmNodeKind.Attribute:
                ret = IXdmNode.CreateAttribute(src.Name!, src.Value!);
                break;
            case XdmNodeKind.Text:
                ret = IXdmNode.CreateText(src.Value!);
                ret.DisableOutputEscaping = src.DisableOutputEscaping;
                break;
            case XdmNodeKind.Comment:
                ret = IXdmNode.CreateComment(src.Value!);
                if (src.Line > 0 || src.Column > 0)
                    ret.SetLocation(src.Line, src.Column);
                break;
            case XdmNodeKind.ProcessingInstruction:
                ret = IXdmNode.CreateProcessingInstruction(src.Name!.LocalName, src.Value!);
                if (src.Line > 0 || src.Column > 0)
                    ret.SetLocation(src.Line, src.Column);
                break;
            default:
                throw new ArgumentException("Cannot copy a node of kind " + src.Kind);
        }
        if (src.BaseUri != null)
            ret.BaseUri = src.BaseUri;
        if (src.IsElement || src.IsAttribute)
        {
            ret.IdKind = src.IdKind;
            // The annotation of a node with a schema type is the name of that type
            if (src.SchemaType != null)
                ret.SchemaType = src.SchemaType;
            else
                ret.TypeAnnotation = src.TypeAnnotation;
        }
        return ret;
    }

    /// <summary>
    /// A deep copy of the whole tree of a node, numbered in document order, for a
    /// reader that must not write to the original (an unnumbered tree would be
    /// numbered on demand, without synchronisation). Iterative, so the depth of
    /// the tree does not matter. Namespace nodes are not stored and so not
    /// copied; the copy has no recorded maximum depth or attribute namespaces, so
    /// readers fall back to their walks.
    /// </summary>
    internal static IXdmNode CopyTreeOf(IXdmNode node, Wrapper<IXdmNode> copyOfNode)
    {
        IXdmNode srcRoot = node.Root;
        IXdmNode dstRoot = CopyNodeShallow(srcRoot);
        // Pairs of a source node whose attributes and children are still to be copied and its copy
        List<IXdmNode> srcStack = new();
        List<IXdmNode> dstStack = new();
        srcStack.Add(srcRoot);
        dstStack.Add(dstRoot);
        while (srcStack.Count != 0)
        {
            IXdmNode src = srcStack.RemoveLast();
            IXdmNode dst = dstStack.RemoveLast();
            if (src == node)
                copyOfNode.Set(dst);
            int attrs = src.AttributeCount;
            for (int i = 0; i < attrs; i++)
            {
                IXdmNode attr = src.GetAttributeAtIndex(i);
                IXdmNode attrCopy = CopyNodeShallow(attr);
                dst.AddAttribute(attrCopy);
                if (attr == node)
                    copyOfNode.Set(attrCopy);
            }
            int count = src.ChildCount;
            for (int i = 0; i < count; i++)
            {
                IXdmNode child = src.GetChildAtIndex(i);
                IXdmNode childCopy = CopyNodeShallow(child);
                dst.AppendChild(childCopy);
                if (child.ChildCount > 0 || child.AttributeCount > 0 || child == node)
                {
                    srcStack.Add(child);
                    dstStack.Add(childCopy);
                }
            }
        }
        dstRoot.AssignDocumentOrder();
        return dstRoot;
    }
}
