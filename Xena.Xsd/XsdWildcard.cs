// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// An <code>xs:any</code> or <code>xs:anyAttribute</code> - go-xslt
/// <code>wildcard</code>. The string-valued properties keep go-xslt's values
/// (see the constants).
/// </summary>
sealed class XsdWildcard : IXsdTerm
{
    internal const string NsAny = "any";
    internal const string NsOther = "other";
    internal const string NsList = "list";

    internal const string ProcessStrict = "strict";
    internal const string ProcessLax = "lax";
    internal const string ProcessSkip = "skip";

    /// <summary>.NS_ANY, .NS_OTHER or .NS_LIST.</summary>
    internal string nsMode = "";
    /// <summary>For .NS_LIST: the namespaces, <code>##local</code> as the empty string.</summary>
    internal List<string> namespaces = new();
    /// <summary>The schema target namespace (for <code>##other</code>).</summary>
    internal string targetNS = "";
    /// <summary>strict, lax or skip (the raw attribute value).</summary>
    internal string process = "";
    /// <summary>XSD 1.1 <code>@notNamespace</code> (<code>##local</code> as the empty string).</summary>
    internal List<string> notNS = new();
    /// <summary>XSD 1.1 <code>@notQName</code> names, <code>##definedSibling</code> filled in later.</summary>
    internal List<XsdName> notNames = new();
    internal bool notSibling;
    /// <summary><code>@notQName</code> listed <code>##defined</code>; its expansion is .m_aNotDefNames.</summary>
    internal bool notDefined;
    internal List<XsdName> notDefNames = new();
    /// <summary>
    /// When non-empty this is a union wildcard: a name matches iff it matches any
    /// part.
    /// </summary>
    internal List<XsdWildcard> parts = new();


    internal static XsdWildcard AnyLax()
    {
        XsdWildcard ret = new XsdWildcard();
        ret.nsMode = NsAny;
        ret.process = ProcessLax;
        return ret;
    }

    internal static int ProcessRank(string process)
    {
        switch (process)
        {
            case ProcessSkip:
                return 0;
            case ProcessLax:
                return 1;
            default:
                return 2;
        }
    }

    internal bool AdmitsNamespace(string ns)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (this.parts.Count != 0)
        {
            foreach (var part in this.parts)
                if (part.AdmitsNamespace(ns))
                    return true;
            return false;
        }
        if (this.notNS.Contains(ns))
            return false;
        switch (this.nsMode)
        {
            case NsOther:
                return !ns.Equals(this.targetNS) && ns.Length != 0;
            case NsList:
                return this.namespaces.Contains(ns);
            default:
                return true;
        }
    }

    internal bool AdmitsUnnamedNamespace()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (this.parts.Count != 0)
        {
            foreach (var part in this.parts)
                if (part.AdmitsUnnamedNamespace())
                    return true;
            return false;
        }
        return NsAny.Equals(this.nsMode) || NsOther.Equals(this.nsMode);
    }

    /// <summary>
    /// Add the namespaces this wildcard names (list members, <code>##other</code>
    /// target namespace, <code>@notNamespace</code>), also those of the parts of
    /// a union.
    /// </summary>
    internal void CollectNamedNamespaces(HashSet<string> target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var part in this.parts)
            part.CollectNamedNamespaces(target);
        target.UnionWith(this.namespaces);
        target.UnionWith(this.notNS);
        target.Add(this.targetNS);
    }

    /// <summary>
    /// go-xslt <code>excludesDefined</code>: whether <code>##defined</code> is
    /// among the disallowed names. A union excludes it only where every part
    /// does (XSD 1.1 Part 1, 3.10.6.3), also through nested unions.
    /// </summary>
    internal bool ExcludesDefined()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (this.parts.Count == 0)
            return this.notDefined;
        foreach (var part in this.parts)
            if (!part.ExcludesDefined())
                return false;
        return true;
    }

    /// <summary>
    /// Add the names excluded by <code>@notQName</code> of this wildcard and of
    /// the parts of a union.
    /// </summary>
    internal void CollectNotNames(List<XsdName> target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var part in this.parts)
            part.CollectNotNames(target);
        target.AddRange(this.notNames);
    }

    internal bool Admits(XsdName name, bool useDefined)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (this.parts.Count != 0)
        {
            bool partsUseDefined = useDefined && ExcludesDefined();
            foreach (var part in this.parts)
                if (part.Admits(name, partsUseDefined))
                    return true;
            return false;
        }
        string ns = name.Space;
        if (this.notNS.Contains(ns))
            return false;
        if (this.notNames.Contains(name))
            return false;
        if (useDefined && this.notDefNames.Contains(name))
            return false;
        switch (this.nsMode)
        {
            case NsAny:
                return true;
            case NsOther:
                return !ns.Equals(this.targetNS) && ns.Length != 0;
            case NsList:
                return this.namespaces.Contains(ns);
            default:
                return false;
        }
    }

    /// <summary>go-xslt <code>wildcardMatches</code>.</summary>
    internal bool Matches(XsdName name)
    {
        return Admits(name, true);
    }

    public override string ToString()
    {
        return "XsdWildcard[" + this.nsMode + " " + this.namespaces + " " + this.process + "]";
    }
}
