// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Fn;
using Xena.XPath.Ops;
using Xena.XPath.Value;
using Xena.XPath.Xdm;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd;

/// <summary>
/// XSD 1.1 assertions (xs:assert, xs:assertion) and conditional type assignment
/// (xs:alternative) at validation time (go-xslt <code>xsd11.go</code>). Both
/// evaluate an XPath test compiled with the schema against the element being
/// validated. They are enforced only in 1.1 mode.
/// </summary>
sealed class XsdAssertions
{
    /// <summary>The variable <code>$value</code> of assertions.</summary>
    internal static readonly XdmQName VarValue = new XdmQName("value");

    /// <summary>The maximum length of a complex type's base chain that is followed.</summary>
    private const int MaxBaseChain = 64;

    /// <summary>
    /// The resources of the dynamic context of assertions and type alternatives
    /// (XSD 1.1 Part 1, 3.13.4.2): no available documents, no available
    /// collections, and the default collection is the empty sequence.
    /// </summary>
    private static readonly IResourceResolver Resolver = new ResolverImpl();

    private static readonly XsdAssertions Instance = new XsdAssertions();

    private XsdAssertions()
    {}

    /// <summary>
    /// A dynamic context for an assertion or type alternative test with the
    /// resources XSD 1.1 Part 1, 3.13.4.2 prescribes (see .RESOLVER); the
    /// caller adds the focus and <code>$value</code>.
    /// </summary>
    private static DynamicContext CreateContext(CompiledXPath xPath)
    {
        DynamicContext ret = xPath.CreateDynamicContext();
        ret.SetResourceResolver(Resolver);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>typedSimpleValue</code>: cast an already validated lexical to
    /// its primitive's typed atomic; on a cast the engine cannot do, the untyped
    /// reading stands in.
    /// </summary>
    private static XdmAtomic TypedSimpleValue(string value, AtomicType? prim)
    {
        if (prim != null)
        {
            XdmAtomic? atomic = XsdValueCompare.CastOrNull(value, prim.Value);
            if (atomic != null)
                return atomic;
        }
        return XdmAtomic.Untyped(value);
    }

    /// <summary>
    /// Evaluate an assertion or type alternative test and take its effective
    /// boolean value. Any dynamic error, an XPathException as well as a
    /// runtime exception of the engine, counts as <code>false</code>: the
    /// assertion is not satisfied (3.13.4.1) and the alternative is not selected
    /// (3.12.4). Nothing is reported for the error itself.
    /// </summary>
    private static bool IsTrue(CompiledXPath xPath, DynamicContext ctx)
    {
        try
        {
            return Atomizer.GetEffectiveBooleanValue(xPath.Evaluate(ctx));
        }
        catch (XPathException)
        {
            // Any dynamic error makes an assertion not satisfied, and a type
            // alternative not selected (3.13.4.1, 3.12.4)
            return false;
        }
        catch (Exception)
        {
            // Same for an error of the engine outside the XPath error codes
            return false;
        }
    }

    /// <summary>
    /// The schema type an assertion copy of a node gets: the type its content was
    /// validated against, for a union the member that accepted the value.
    /// </summary>
    private static void Annotate(XsdValidationRun run, IXdmNode copy, IXdmNode src)
    {
        XsdSimpleType? type = run.GetAssertType(src);
        if (type != null)
        {
            // An element whose value constraint supplied the value: that value
            // selects the union member
            string? supplied = src.IsElement ? run.GetSuppliedText(src) : null;
            copy.SchemaType = run.GetAssertSchemaType(type, supplied != null ? supplied : src.StringValue, src);
        }
    }

    /// <summary>
    /// Copy one node for the assertion tree, without its children. A text node
    /// becomes a new text node with the same value. An element becomes a new
    /// element with the same name, location and declared namespaces, carrying:
    /// <ul>
    /// <li>value copies of its attributes, each annotated with the type it was
    /// validated against (see ._annotate);</li>
    /// <li>the default or fixed attributes that the run recorded for the element
    /// and that the element does not carry itself, annotated with the attribute
    /// use's simple type when it has one;</li>
    /// <li>for a non-root element, the type annotation of its own simple
    /// content. The root stays unannotated, as its type is the one being
    /// validated.</li>
    /// </ul>
    /// The root also declares the namespaces in scope at the source that it does
    /// not declare itself (the <code>xml</code> prefix excepted): the tree is
    /// detached, so the bindings declared on ancestors would be lost. The source
    /// node is not modified.
    /// </summary>
    private static IXdmNode CloneShallow(XsdValidationRun run, IXdmNode src, bool root)
    {
        if (src.Kind == XdmNodeKind.Text)
            return IXdmNode.CreateText(src.Value!);
        IXdmNode ret = IXdmNode.CreateElement(src.Name!, src.Line, src.Column);
        // The root gets the computed base URI; below it the explicit ones are
        // enough, as xml:base attributes are copied too
        ret.BaseUri = root ? FnAccessor.GetBaseUri(src) : src.BaseUri;
        // Most elements declare nothing: no copy of an empty map for them
        if (src.HasDeclaredNamespaces)
            foreach (var entry in src.DeclaredNamespaces)
                ret.DeclareNamespace(entry.Key, entry.Value);
        if (root)
            foreach (var entry in src.GetInScopeNamespaces() )
                if (!"xml".Equals(entry.Key) && src.GetDeclaredNamespaceUri(entry.Key) == null)
                    ret.DeclareNamespace(entry.Key, entry.Value);
        // Attributes are value-cloned so that their typed annotation lives only on
        // the assertion tree
        int attrs = src.AttributeCount;
        for (int i = 0; i < attrs; ++i)
        {
            IXdmNode attr = src.GetAttributeAtIndex(i);
            IXdmNode copy = IXdmNode.CreateAttribute(attr.Name!, attr.Value!);
            Annotate(run, copy, attr);
            ret.AddAttribute(copy);
        }
        // Attributes the element omitted but whose use carries a default or fixed
        // value constraint are part of the post-schema-validation element the
        // assertion is evaluated against
        Dictionary<IXdmNode, List<DefaultAttr>>? defaults = run.NodeDefaults;
        List<DefaultAttr>? list = defaults == null ? null : defaults.GetValueOrDefault(src);
        if (list != null)
            foreach (DefaultAttr @default in list)
            {
                if (src.GetAttribute(@default.Name.Space, @default.Name.Local) != null)
                    continue;
                IXdmNode copy = IXdmNode.CreateAttribute(new XdmQName(@default.Name.Space, @default.Name.Local), @default.Value);
                if (@default.Type is XsdSimpleType st)
                    copy.SchemaType = run.GetAssertSchemaType(st, @default.Value, src);
                ret.AddAttribute(copy);
            }
        // An already validated simple-typed descendant atomizes to its typed
        // value; the assertion root itself stays untyped - its own type is what is
        // being validated
        if (!root)
            Annotate(run, ret, src);
        // "Where a fixed or default value for an element is defined in the schema,
        // and the element takes this default value, a text node will be created
        // to contain the value" (XDM 6.2.4, which 3.13.4.1 clause 1.3 refers to).
        // That is said of simple content; for mixed content it is left open, and
        // nothing is supplied. An element with a supplied value has no element or
        // text children of its own.
        string? supplied = run.GetSuppliedText(src);
        if (supplied != null && supplied.Length != 0)
            ret.AppendChild(IXdmNode.CreateText(supplied));
        return ret;
    }

    /// <summary>
    /// go-xslt <code>assertTree</code>: the XDM tree an assertion is evaluated
    /// against (3.13.4.2) - a detached copy of the element, so that '/', '//' and
    /// the ancestor axes cannot escape it, with comment and processing
    /// instruction nodes filtered out. Iterative, as the depth is
    /// input-controlled: a depth-first walk whose stack holds, per open source
    /// element, its copy and the index of the next child to copy, so nothing but
    /// the copies is allocated per node.
    /// </summary>
    private static IXdmNode AssertTree(XsdValidationRun run, IXdmNode element)
    {
        IXdmNode ret = CloneShallow(run, element, true);
        IXdmNode[] srcOpen = new IXdmNode[16];
        IXdmNode[] dstOpen = new IXdmNode[16];
        int[] nextChild = new int[16];
        int top = 0;
        srcOpen[0] = element;
        dstOpen[0] = ret;
        while (top >= 0)
        {
            IXdmNode srcParent = srcOpen[top];
            int index = nextChild[top];
            if (index >= srcParent.ChildCount)
            {
                srcOpen[top] = null!;
                dstOpen[top] = null!;
                top--;
                continue;
            }
            nextChild[top] = index + 1;
            IXdmNode src = srcParent.GetChildAtIndex(index);
            XdmNodeKind kind = src.Kind;
            if (kind != XdmNodeKind.Element && kind != XdmNodeKind.Text)
                continue;
            IXdmNode copy = CloneShallow(run, src, false);
            dstOpen[top].AppendChild(copy);
            if (kind == XdmNodeKind.Element && src.ChildCount > 0)
            {
                top++;
                if (top == srcOpen.Length)
                {
                    srcOpen = Arith.CopyOf(srcOpen, top * 2);
                    dstOpen = Arith.CopyOf(dstOpen, top * 2);
                    nextChild = Arith.CopyOf(nextChild, top * 2);
                }
                srcOpen[top] = src;
                dstOpen[top] = copy;
                nextChild[top] = 0;
            }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>inheritedAttrs</code>: the nearest-ancestor values of
    /// {inheritable} attributes not overridden on the element itself (3.3.4.3).
    /// </summary>
    private static List<IXdmNode> InheritedAttrs(XsdValidationRun run, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<IXdmNode> ret = new();
        HashSet<XsdName> have = new();
        int attrs = element.AttributeCount;
        for (int i = 0; i < attrs; ++i)
        {
            XdmQName? name = element.GetAttributeAtIndex(i).Name;
            have.Add(new XsdName(name!.NamespaceUri, name.LocalName));
        }
        for (IXdmNode? anc = element.Parent; anc != null && anc.IsElement; anc = anc.Parent)
        {
            if (!(run.ElementTypeOf(anc) is XsdComplexType ct))
                continue;
            foreach (var use in run.Schema.EffectiveAttrs(ct).Uses)
            {
                XsdName name = use.decl!.name;
                if (!use.inheritable || have.Contains(name))
                    continue;
                IXdmNode? attr = anc.GetAttribute(name.Space, name.Local);
                if (attr != null)
                {
                    ret.Add(attr);
                    have.Add(name);
                }
            }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>effectiveAsserts</code>: the assertions of a complex type
    /// and its base chain.
    /// </summary>
    internal static List<XsdAssertion> EffectiveAsserts(XsdComplexType type)
    {
        List<XsdAssertion> ret = new();
        XsdComplexType cur = type;
        for (int n = 0; cur != null && n < MaxBaseChain; n++)
        {
            ret.AddRange(cur.asserts);
            if (!(cur.baseType is XsdComplexType @base) || cur.derivation.Length == 0)
                break;
            cur = @base;
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>evalSimpleAssertions</code>: run one restriction step's
    /// xs:assertion facets against the typed <code>$value</code>. The focus is
    /// absent, and any dynamic error or non-true result makes the value invalid.
    /// </summary>
    internal static void EvalSimpleAssertions(List<XsdAssertion> asserts, XdmSequence value)
    {
        foreach (var assert in asserts)
        {
            DynamicContext ctx = CreateContext(assert.xPath!).WithVariable(VarValue, value);
            if (!IsTrue(assert.xPath!, ctx))
                throw new XsdInvalidException(XsdError.Of("cvc-assertions-valid", "assertion on the value failed"), assert.msgs);
        }
    }

    /// <summary>The typed <code>$value</code> of a single atomic lexical.</summary>
    internal static XdmSequence TypedAtomicValue(string value, AtomicType? prim)
    {
        return XdmSequence.Of(TypedSimpleValue(value, prim));
    }

    /// <summary>
    /// The typed <code>$value</code> of a list: the sequence of typed items. An
    /// item of a union type has the type of the member that takes it (Datatypes
    /// 1.1 section 2.4.1.3, Structures 1.1 section 3.13.4.1).
    /// </summary>
    internal static XdmSequence TypedListValue(List<string> items, XsdSimpleType? itemType, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<IXdmItem> seq = new(items.Count);
        if (itemType != null && itemType.variety == XsdVariety.Union)
        {
            foreach (var itemText in items)
                foreach (var item in TypedValueOf(itemType, itemText, version))
                    seq.Add(item);
        }
        else
        {
            AtomicType? prim = itemType == null ? null : itemType.ResolvePrim();
            foreach (var itemText in items)
                seq.Add(TypedSimpleValue(itemText, prim));
        }
        return XdmSequence.Of(seq);
    }

    /// <summary>
    /// go-xslt <code>typedValueOf</code>: the typed <code>$value</code> of a
    /// simple-typed lexical - an atomic, a sequence of typed items for a list
    /// (see .typedListValue), or the accepting member's reading for a
    /// union (the items of a list member).
    /// </summary>
    internal static XdmSequence TypedValueOf(XsdSimpleType type, string raw, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string value = XsdWhiteSpace.Apply(type.EffectiveWhiteSpace(), raw);
        switch (type.variety)
        {
            case XsdVariety.List:
                return TypedListValue(XsdLexHelper.XmlFields(value), type.item, version);
            case XsdVariety.Union:
            {
                XsdSimpleType? member = XsdSimpleTypeValidator.FirstMemberRaw(type, value, version);
                return member != null ? TypedValueOf(member, value, version) : XdmSequence.Of(XdmAtomic.Untyped(value));
            }
            default:
                return TypedAtomicValue(value, type.ResolvePrim());
        }
    }

    /// <summary>
    /// go-xslt <code>checkAsserts</code>: evaluate a complex type's assertions
    /// against an element (1.1 only).
    /// </summary>
    internal static void CheckAsserts(XsdValidationRun run, XsdComplexType type, IXdmNode element, List<XsdAssertion> asserts, bool nilled)
    {
        // $value is bound in element-level assertions (3.13.4.1): the typed simple
        // content when the content type is simple, and the empty sequence
        // otherwise - a nilled element included, whatever its content type
        // (clause 2.3.2)
        XdmSequence value = XdmSequence.Empty;
        if (!nilled && type.kind == XsdContentKind.Simple && type.simpleType != null)
        {
            // The [schema actual value] (clause 2.3.1): the value a value constraint
            // supplied, if it did
            string? supplied = run.GetSuppliedText(element);
            value = TypedValueOf(type.simpleType, supplied != null ? supplied : XsdInstanceValidator.ElementText(element), run.Schema.Version);
        }
        IXdmNode tree = AssertTree(run, element);
        foreach (var assert in asserts)
        {
            DynamicContext ctx = CreateContext(assert.xPath!).WithFocus(tree, 1, 1).WithVariable(VarValue, value);
            if (!IsTrue(assert.xPath!, ctx))
                XsdInstanceValidator.Soft(run, new XsdInvalidException(XsdError.Of("cvc-assertion", "assertion failed on " +
                    XsdInstanceValidator.NameOf(element))
                                                                                                                                        .WithLocation(element.Line, element.Column), assert.msgs), element);
        }
    }

    /// <summary>go-xslt <code>selectAlternativeType</code>: conditional type assignment.</summary>
    internal static IXsdType? SelectAlternativeType(XsdValidationRun run, XsdElementDecl decl, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // The test sees the element's attributes, inherited ones included
        // (3.4.4.1), but not its children (3.12.4: the [children] of the copy are
        // empty). The parent is not kept: the in-scope namespaces are copied, and
        // a test cannot legitimately depend on anything else outside the element
        IXdmNode copy = IXdmNode.CreateElement(element.Name!, element.Line, element.Column);
        // [base URI] is a base information set property: the copy keeps it
        // (3.12.4 clause 1.1, appendix D)
        copy.BaseUri = FnAccessor.GetBaseUri(element);
        foreach (var entry in element.GetInScopeNamespaces() )
            if (!"xml".Equals(entry.Key))
                copy.DeclareNamespace(entry.Key, entry.Value);
        int attrs = element.AttributeCount;
        for (int i = 0; i < attrs; ++i)
        {
            IXdmNode attr = element.GetAttributeAtIndex(i);
            copy.AddAttribute(IXdmNode.CreateAttribute(attr.Name!, attr.Value!));
        }
        foreach (var attr in InheritedAttrs(run, element))
            copy.AddAttribute(IXdmNode.CreateAttribute(attr.Name!, attr.Value!));
        foreach (var alt in decl.alternatives)
        {
            if (alt.xPath == null)
            {
                // The default alternative
                return alt.type;
            }
            DynamicContext ctx = CreateContext(alt.xPath).WithFocus(copy, 1, 1);
            if (IsTrue(alt.xPath, ctx))
                return alt.type;
        }
        return null;
    }

    private sealed class ResolverImpl : IResourceResolver
    {
        public IXdmNode? ResolveDocument(ResourceUri uri)
        {
            return null;
        }

        public string? ResolveText(ResourceUri uri, string? encoding)
        {
            return null;
        }


        public IReadOnlyList<IXdmItem>? ResolveCollection(ResourceUri uri)
        {
            return uri.AbsoluteUri.Length == 0 ? [] : null;
        }


        public IReadOnlyList<string>? ResolveUriCollection(ResourceUri uri)
        {
            return uri.AbsoluteUri.Length == 0 ? [] : null;
        }
    }
}
