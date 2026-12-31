// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Ops;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// A selector or field of an identity constraint in the restricted XPath
/// subset of XSD 1.1 Part 1 section 3.11.6 (<code>(.//)? Step ('/' Step)*</code>
/// alternatives joined by <code>|</code>, a step being <code>.</code>, a child
/// name test or, as a field's last step, an attribute name test), evaluated
/// directly on the tree instead of by the XPath engine. The result is the node
/// sequence the XPath expression gives: in document order without duplicates.
/// A direct walk avoids the document-wide name index the XPath engine builds
/// for its early exit on names the document does not contain, which is the
/// dominant cost when a constraint is evaluated once on a large document.
/// 
/// Names are resolved when the path is parsed, exactly as the compiled XPath
/// resolves them: a prefix against the namespaces in scope at the
/// xs:selector or xs:field element, an unprefixed element name against the
/// xpathDefaultNamespace, an unprefixed attribute name to no namespace.
/// </summary>
sealed class XsdIdentityPath
{
    internal enum StepKind
    {
        /// <summary><code>.</code>: self::node().</summary>
        Self,
        /// <summary>A child name test.</summary>
        Element,
        /// <summary>An attribute name test.</summary>
        Attribute
    }

    /// <summary>
    /// One step: its kind and the expanded name it tests, <code>null</code>
    /// meaning any namespace or any local name.
    /// </summary>
    internal sealed class Step
    {
        internal readonly StepKind kind;
        internal readonly string? namespaceUri;
        internal readonly string? localName;

        internal Step(StepKind kind, string? namespaceUri, string? localName)
        {
            this.kind = kind;
            this.namespaceUri = namespaceUri;
            this.localName = localName;
        }

        internal bool MatchesName(IXdmNode node)
        {
            XdmQName? name = node.Name;
            if (name == null)
                return false;
            if (this.namespaceUri != null && !this.namespaceUri.Equals(name.NamespaceUri))
                return false;
            return this.localName == null || this.localName.Equals(name.LocalName);
        }

        internal bool MatchesName(XsdName name)
        {
            if (this.namespaceUri != null && !this.namespaceUri.Equals(name.Space))
                return false;
            return this.localName == null || this.localName.Equals(name.Local);
        }
    }

    /// <summary>
    /// An element from which a field would select attributes, with the name test
    /// of the attribute step.
    /// </summary>
    internal sealed class AttributeOwner
    {
        private readonly IXdmNode element;
        private readonly Step test;

        internal AttributeOwner(IXdmNode element, Step test)
        {
            this.element = element;
            this.test = test;
        }


        internal IXdmNode Element => this.element;

        internal bool MatchesName(XsdName name)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return this.test.MatchesName(name);
        }
    }

    /// <summary>One alternative of the union: an optional <code>.//</code> and its steps.</summary>
    private sealed class Alternative
    {
        internal readonly bool descendant;
        internal readonly List<Step> steps;
        internal readonly bool ordered;
        /// <summary>
        /// For an alternative that ends in an attribute step: the alternative that
        /// selects the elements the attributes are taken from (the steps before
        /// it, or <code>.</code> if there are none), otherwise <code>null</code>.
        /// </summary>
        internal readonly Alternative? owners;

        internal Alternative(bool descendant, List<Step> steps)
        {
            this.descendant = descendant;
            this.steps = steps;
            Step? last = steps.LastOrNull();
            if (last != null && last.kind == StepKind.Attribute)
            {
                List<Step> ownerSteps = new(steps.SubList(0, steps.Count - 1));
                if (ownerSteps.Count == 0)
                    ownerSteps.Add(new Step(StepKind.Self, null, null));
                this.owners = new Alternative(descendant, ownerSteps);
            }
            else
                this.owners = null;
            // Ordered: the nodes come in document order; flat: no node of the set is
            // an ancestor of another. A leading .// gives an ordered set that is not
            // flat. A child step from a flat ordered set keeps both properties, a
            // child step from a set that is not flat loses the order. The attributes
            // of a node precede its descendants in document order, so an attribute
            // step keeps the order and gives a flat set
            bool ordered = true;
            bool flat = !descendant;
            for (int i = descendant && steps.FirstOrNull()!.kind == StepKind.Element ? 1 : 0; i < steps.Count; i++)
                switch (steps[i].kind)
                {
                    case XsdIdentityPath.StepKind.Element:
                        ordered = ordered && flat;
                        break;
                    case XsdIdentityPath.StepKind.Attribute:
                        flat = true;
                        break;
                    default:
                        break;
                }
            this.ordered = ordered;
        }
    }

    private readonly List<Alternative> alternatives;
    private readonly bool ownAttribute;

    private XsdIdentityPath(List<Alternative> alternatives)
    {
        this.alternatives = alternatives;
        // One alternative of self steps and an attribute step with an exact name
        bool ownAttribute = false;
        if (alternatives.Count == 1)
        {
            Alternative? alt = alternatives.FirstOrNull();
            Step? last = alt!.steps.LastOrNull();
            ownAttribute = !alt.descendant &&
                last!.kind == StepKind.Attribute &&
                last.namespaceUri != null &&
                last.localName != null;
            for (int i = 0; i < alt.steps.Count - 1; i++)
                if (alt.steps[i].kind != StepKind.Self)
                    ownAttribute = false;
        }
        this.ownAttribute = ownAttribute;
    }

    /// <summary>
    /// Parse a name test (<code>*</code>, <code>p:*</code>, an NCName or a
    /// QName) into a step.
    /// </summary>
    private static Step? ParseNameTest(StepKind kind, string test, IXdmNode host, string defaultNS)
    {
        if ("*".Equals(test))
            return new Step(kind, null, null);
        int colon = test.IndexOf(':');
        if (colon < 0)
        {
            if (!XsdLexical.IsNCName(test))
                return null;
            return new Step(kind, kind == StepKind.Element ? defaultNS : "", test);
        }
        string prefix = test[0..colon];
        string local = test[(colon + 1)..];
        if (!XsdLexical.IsNCName(prefix))
            return null;
        string? namespaceUri = XsdNodes.LookupPrefix(host, prefix);
        if (namespaceUri == null)
            return null;
        if ("*".Equals(local))
            return new Step(kind, namespaceUri, null);
        if (!XsdLexical.IsNCName(local))
            return null;
        return new Step(kind, namespaceUri, local);
    }

    /// <summary>
    /// Parse one step: <code>.</code>, a name test with an optional
    /// <code>child::</code>, or <code>@</code> / <code>attribute::</code> with a
    /// name test.
    /// </summary>
    private static Step? ParseStep(string step, IXdmNode host, string defaultNS)
    {
        if (".".Equals(step))
            return new Step(StepKind.Self, null, null);
        if (step.StartsWith("@", StringComparison.Ordinal))
            return ParseNameTest(StepKind.Attribute, step[1..], host, defaultNS);
        if (step.StartsWith("attribute::", StringComparison.Ordinal))
            return ParseNameTest(StepKind.Attribute, step["attribute::".Length ..], host, defaultNS);
        if (step.StartsWith("child::", StringComparison.Ordinal))
            return ParseNameTest(StepKind.Element, step["child::".Length ..], host, defaultNS);
        if (step.Contains("::"))
            return null;
        return ParseNameTest(StepKind.Element, step, host, defaultNS);
    }

    /// <summary>
    /// Parse a selector or field that passed
    /// IXdmNode).
    /// All whitespace is dropped first (no token of the subset contains any), the
    /// expression is split at <code>|</code>, each alternative at <code>/</code>
    /// after an optional leading <code>.//</code>.
    /// </summary>
    internal static XsdIdentityPath? Parse(string expr, IXdmNode host, string defaultNS)
    {
        string collapsed = string.Join("", XsdLexHelper.XmlFields(expr));
        List<Alternative> alternatives = new();
        foreach (var path in collapsed.Split('|'))
        {
            bool descendant = path.StartsWith(".//", StringComparison.Ordinal);
            string rest = descendant ? path[3..] : path;
            if (rest.Length == 0)
                return null;
            string[] parts = rest.Split('/');
            List<Step> steps = new();
            for (int i = 0; i < parts.Length; i++)
            {
                Step? step = ParseStep(parts[i], host, defaultNS);
                if (step == null)
                    return null;
                if (step.kind == StepKind.Attribute && i < parts.Length - 1)
                    return null;
                steps.Add(step);
            }
            alternatives.Add(new Alternative(descendant, steps));
        }
        return alternatives.Count == 0 ? null : new XsdIdentityPath(alternatives);
    }

    /// <summary>
    /// Collect the descendants of a node (all kinds except attributes and
    /// namespaces) in document order, iteratively; with <code>bSelf</code> the
    /// node itself comes first. With <code>aFilter</code> only elements passing
    /// its name test are collected.
    /// </summary>
    private static void CollectDescendants(IXdmNode node, bool self, Step? filter, List<IXdmNode> @out)
    {
        if (self)
            @out.Add(node);
        Stack<IXdmNode> stack = new();
        for (int i = node.ChildCount - 1; i >= 0; --i)
            stack.Push(node.GetChildAtIndex(i));
        while (stack.Count != 0)
        {
            IXdmNode cur = stack.Pop();
            if (filter == null || (cur.IsElement && filter.MatchesName(cur)))
                @out.Add(cur);
            for (int i = cur.ChildCount - 1; i >= 0; --i)
                stack.Push(cur.GetChildAtIndex(i));
        }
    }

    /// <summary>Evaluate one alternative from a context node.</summary>
    private static List<IXdmNode> EvaluateAlternative(Alternative alt, IXdmNode context)
    {
        List<IXdmNode> cur = new();
        int firstCount = 0;
        if (alt.descendant)
        {
            Step? first = alt.steps.FirstOrNull();
            if (first!.kind == StepKind.Element)
            {
                // descendant-or-self::node()/child::N is descendant::N
                CollectDescendants(context, false, first, cur);
                firstCount = 1;
            }
            else
                CollectDescendants(context, true, null, cur);
        }
        else
            cur.Add(context);
        for (int stepCount = firstCount; stepCount < alt.steps.Count; stepCount++)
        {
            Step step = alt.steps[stepCount];
            if (step.kind == StepKind.Self)
                continue;
            List<IXdmNode> next = new();
            if (step.kind == StepKind.Element)
            {
                foreach (var node in cur)
                {
                    int count = node.ChildCount;
                    for (int i = 0; i < count; ++i)
                    {
                        IXdmNode child = node.GetChildAtIndex(i);
                        if (child.IsElement && step.MatchesName(child))
                            next.Add(child);
                    }
                }
            }
            else
            {
                foreach (var node in cur)
                {
                    int count = node.AttributeCount;
                    for (int i = 0; i < count; ++i)
                    {
                        IXdmNode attr = node.GetAttributeAtIndex(i);
                        if (step.MatchesName(attr))
                            next.Add(attr);
                    }
                }
            }
            cur = next;
        }
        return cur;
    }

    /// <summary>Evaluate the path with a node as context item.</summary>
    internal List<IXdmNode> Evaluate(IXdmNode context)
    {
        List<IXdmNode> ret;
        if (this.alternatives.Count == 1)
        {
            Alternative? alt = this.alternatives.FirstOrNull();
            ret = EvaluateAlternative(alt!, context);
            if (alt!.ordered)
                return ret;
        }
        else
        {
            ret = new();
            foreach (var alt in this.alternatives)
                ret.AddRange(EvaluateAlternative(alt, context));
        }
        // A union or a set that lost its order: sort and drop duplicates
        ret.Sort(IXdmNode.CompareDocumentOrder);
        List<IXdmNode> unique = new(ret.Count);
        IXdmNode? prev = null;
        foreach (var node in ret)
            if (node != prev)
            {
                unique.Add(node);
                prev = node;
            }
        return unique;
    }

    internal bool IsOwnAttribute => this.ownAttribute;

    /// <summary>
    /// The elements from which the alternatives that end in an attribute step
    /// take their attributes, each with the name test of that step: what an
    /// absent attribute with a default or fixed value would be selected from.
    /// </summary>
    internal List<AttributeOwner> GetAttributeOwners(IXdmNode context)
    {
        List<AttributeOwner> ret = new();
        foreach (var alt in this.alternatives)
            if (alt.owners != null)
            {
                Step? test = alt.steps.LastOrNull();
                foreach (var owner in EvaluateAlternative(alt.owners, context))
                    if (owner.IsElement)
                        ret.Add(new AttributeOwner(owner, test!));
            }
        return ret;
    }
}
