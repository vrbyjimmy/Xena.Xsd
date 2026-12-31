// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd;

/// <summary>
/// Evaluation of identity constraints on an instance (the run-time half of
/// go-xslt <code>identity.go</code>: key tables, tuples, keyref checks). The
/// compile-time half (parsing, the restricted XPath grammar, keyref
/// cross-checks) is part of the loader (XsdIdentityCompiler).
/// </summary>
sealed class XsdIdentityValidator
{
    private const string TupleSep = "\u0000";
    // Starts every item key of a list key that does not have exactly one item;
    // no XML character
    private const string ListSep = "\u0001";
    private const int MaxDepth = 64;
    // The key prefix of each primitive type ("STRING:"), by ordinal, so that it is
    // not concatenated again for every field value
    private static readonly string[] PrimPrefixes = new string[Enum.GetValues<AtomicType>().Length];

    static XsdIdentityValidator()
    {
        foreach (var e in Enum.GetValues<AtomicType>())
            PrimPrefixes[(int)e] = e.ToString() + ":";
    }

    private static readonly XsdIdentityValidator Instance = new XsdIdentityValidator();

    private XsdIdentityValidator()
    {}

    /// <summary>
    /// The set of key tuples gathered for one key/unique constraint at one scope
    /// element (go-xslt <code>keyTable</code>).
    /// </summary>
    internal sealed class KeyTable
    {
        private readonly HashSet<string> tuples = new();

        internal bool Contains(string tuple)
        {
            return this.tuples.Contains(tuple);
        }

        internal bool Add(string? tuple)
        {
            return this.tuples.Add(tuple!);
        }


        internal IEnumerable<string> Tuples()
        {
            return this.tuples;
        }
    }

    /// <summary>
    /// go-xslt <code>evalNodes</code>: the nodes a selector or field selects from
    /// a context node, in document order. A path parsed at compile time is
    /// walked directly on the tree; otherwise the compiled XPath is evaluated.
    /// </summary>
    private static List<IXdmNode> EvalNodes(CompiledXPath xPath, XsdIdentityPath? path, IXdmNode context)
    {
        if (path != null)
            return path.Evaluate(context);
        XdmSequence seq;
        try
        {
            DynamicContext ctx = xPath.CreateDynamicContext().WithFocus(context, 1, 1);
            seq = xPath.Evaluate(ctx);
        }
        catch (XPathException ex)
        {
            throw new XsdUnsupportedException("identity-constraint XPath " +
                XsdLexHelper.Quote(xPath.Source) +
                " cannot be evaluated: " +
                ex.Message, ex);
        }
        List<IXdmNode> ret = new();
        foreach (var item in seq)
            if (item is IXdmNode node)
                ret.Add(node);
        return ret;
    }

    /// <summary>
    /// An attribute that a field selects although the instance does not have it:
    /// the element and the attribute use whose default or fixed value supplies
    /// it.
    /// </summary>
    private sealed record DefaultedAttribute(IXdmNode Owner, XsdAttributeUse Use)
    {}

    /// <summary>
    /// go-xslt <code>defaultedAttrs</code>: the absent attributes with a default
    /// or fixed value that a field selects. The post-schema-validation infoset
    /// has them (XSD 1.1 section 3.11.4, its Note: the attributes supplied by
    /// default are part of it), so they count for every kind of constraint like
    /// present ones, from every alternative of the field that ends in an
    /// attribute step. A field the parsed path subset does not cover is
    /// evaluated by the XPath engine and gets none.
    /// </summary>
    private static List<DefaultedAttribute> AbsentAttrDefaults(XsdValidationRun run, XsdIdentityPath? path, IXdmNode target)
    {
        List<DefaultedAttribute> ret = new();
        if (path == null)
            return ret;
        foreach (var owner in path.GetAttributeOwners(target))
        {
            IXdmNode element = owner.Element;
            if (!(run.ElementTypeOf(element) is XsdComplexType ct) || !run.IsICNodeVisible(element))
                continue;
            foreach (var use in run.Schema.EffectiveAttrs(ct).Uses)
            {
                if (use.prohibited || !(use.hasDefault || use.hasFixed))
                    continue;
                XsdName name = use.decl!.name;
                if (!owner.MatchesName(name) || element.GetAttribute(name.Space, name.Local) != null)
                    continue;
                bool seen = false;
                foreach (var prev in ret)
                    if (prev.Owner == element && prev.Use == use)
                        seen = true;
                if (!seen)
                    ret.Add(new DefaultedAttribute(element, use));
            }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>fieldTypeOK</code>: enforce cvc-identity-constraint.3: a
    /// field must select a node with a simple type - a simple-typed element, an
    /// element whose complex type has simple content, or a declared attribute. An
    /// untyped (anyType) element, an element-only/mixed complex type, or an
    /// attribute known only through a skip wildcard has no key value.
    /// </summary>
    private static void FieldTypeOK(XsdValidationRun run, IXdmNode node)
    {
        IXdmNode? owner = node.IsAttribute ? node.Parent : node;
        if (owner == null || !owner.IsElement)
            return;
        IXsdType? type = run.ElementTypeOf(owner);
        if (node.IsAttribute)
        {
            if (!(type is XsdComplexType ct))
                return; // conservative: owner's type unknown or simple
                    XsdName name = XsdInstanceValidator.NameOf(node);
            foreach (var use in run.Schema.EffectiveAttrs(ct).Uses)
                if (use.decl!.name.Equals(name))
                    return; // declared attribute - always simple-typed
                        if (run.Schema.attributes.ContainsKey(name))
                return; // matched via a wildcard, assessed against its global decl
                    if (XsdConstants.NsXsi.Equals(name.Space) || XsdConstants.NsXml.Equals(name.Space))
                return;
            throw XsdCompiler.Invalid("cvc-identity-constraint.3", "field selects attribute " + name + ", which has no declaration");
        }
        if (type is XsdComplexType ct2 && XsdComponentParser.SimpleContentType(ct2) == null)
            throw XsdCompiler.Invalid("cvc-identity-constraint.3", "field selects element " +
                XsdInstanceValidator.NameOf(owner) +
                ", whose type has no simple content");
    }

    /// <summary>
    /// go-xslt <code>declaredTypeOf</code>: the simple type an identity-constraint
    /// field's value is validated against. Key comparison happens in the type's
    /// value space, so the type has to be known even when the instance carries no
    /// xsi:type: a field on two xs:decimal elements must see "1.0" and "1.00" as
    /// the same key. The type is found by walking from the document element down
    /// to the node (identity constraints are evaluated at a scope element before
    /// its subtree has been walked, so nothing is recorded yet).
    /// </summary>
    private static XsdSimpleType? DeclaredTypeOf(XsdValidationRun run, IXdmNode node)
    {
        IXdmNode? owner = node.IsAttribute ? node.Parent : node;
        if (owner == null || !owner.IsElement)
            return null;
        IXsdType? type = run.ElementTypeOf(owner);
        if (type == null)
            return null;
        if (node.IsAttribute)
        {
            if (!(type is XsdComplexType ct))
                return null;
            XsdName name = XsdInstanceValidator.NameOf(node);
            XsdEffectiveAttributes attrs = run.Schema.EffectiveAttrs(ct);
            foreach (var use in attrs.Uses)
                if (use.decl!.name.Equals(name))
                    return use.decl.type;
            // An attribute taken by a strict or lax wildcard is assessed against its
            // global declaration, so its key value is a value of that type (XSD 1.1
            // section 3.11.4): 1 and 01 of an xs:int are one key
            XsdWildcard? wc = attrs.Wildcard;
            XsdAttributeDecl? global = run.Schema.attributes.Get(name);
            if (global != null &&
                wc != null &&
                !XsdWildcard.ProcessSkip.Equals(wc.process) &&
                wc.Matches(name))
                return global.type;
            return null;
        }
        return XsdComponentParser.SimpleContentType(type);
    }

    private static bool IsDateTimePrim(AtomicType prim)
    {
        switch (prim)
        {
            case AtomicType.DateTime:
            case AtomicType.DateTimeStamp:
            case AtomicType.Date:
            case AtomicType.Time:
            case AtomicType.GYear:
            case AtomicType.GYearMonth:
            case AtomicType.GMonth:
            case AtomicType.GMonthDay:
            case AtomicType.GDay:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// go-xslt <code>canonAtomic</code>: render one atomic value in its type's
    /// value space, prefixed with the type so values of different types cannot
    /// collide.
    /// </summary>
    private static string? CanonAtomic(XsdSimpleType type, IXdmNode node, string raw)
    {
        AtomicType prim = XsdComponentChecks.XsdPrimitiveOf(type.ResolvePrim());
        string prefix = PrimPrefixes[(int)prim];
        // Fast path: a cast to xs:string gives the value unchanged (its whiteSpace
        // processing was applied by the caller)
        if (prim == AtomicType.String)
            return prefix + raw;
        if (prim == AtomicType.QName || prim == AtomicType.Notation)
        {
            // QName values are equal when their namespace and local part match; the
            // prefix carries no identity of its own
            IXdmNode scope = node.IsAttribute && node.Parent != null ? node.Parent : node;
            return prefix + XsdNodes.ResolveQName(scope, raw);
        }
        string value = raw;
        if (prim == AtomicType.Time)
        {
            // Section 3.3.8: the time value space maps 24:00:00 to 00:00:00 of the
            // same (arbitrary) reference date - normalise before casting so the
            // dummy date does not roll over
            string trimmed = JavaText.Strip(value);
            if (trimmed.StartsWith("24:", StringComparison.Ordinal))
                value = "00:" + trimmed[3..];
        }
        XdmAtomic? atomic = XsdValueCompare.CastOrNull(value, prim);
        if (atomic == null)
            return null;
        if (IsDateTimePrim(prim))
        {
            // Key identity is on the timeline for timezoned values (02:00:00-05:00
            // equals 07:00:00Z); values without a timezone live in their own
            // partition and never collide with timezoned ones
            if (atomic.Value is XdmDateTimeValue dt && dt.HasTimezone)
                return prefix + "Z:" + dt.GetEpochSeconds(0).StripTrailingZeros().ToPlainString();
            return prefix + "-:" + atomic.Lexical;
        }
        // The two zeros of xs:float and xs:double are equal (Datatypes 1.1
        // section 3.3.5; identical in 1.0)
        if ((prim == AtomicType.Double || prim == AtomicType.Float) && atomic.GetAsDouble() == 0)
            return prefix + "0";
        return prefix + atomic.Lexical;
    }

    /// <summary>go-xslt <code>nodeStringValue</code>.</summary>
    private static string NodeStringValue(IXdmNode node)
    {
        return (node.IsAttribute ? node.Value : node.StringValue)!;
    }

    /// <summary>
    /// go-xslt <code>fieldKeyValue</code>: the comparison key for one
    /// identity-constraint field value. Values are compared in their type's value
    /// space (Datatypes 1.1 section 2.2.2), so the value is canonicalised and
    /// prefixed with the type: boolean "1" and decimal "1" are distinct keys, while
    /// decimal "1.0" and "1.00" are the same one. A union value is the value of
    /// the first member that accepts it (with that member's whiteSpace), a list
    /// with one item equals that item, and a list of any other length is the keys
    /// of its items, each after .LIST_SEP. Without a determinable type it
    /// falls back to the collapsed lexical string.
    /// </summary>
    private static string FieldKeyValueRecursive(XsdSimpleType? type, IXdmNode scope, string value, XsdVersion version, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null)
            return XsdWhiteSpace.CollapseText(value);
        // The comparison value is the field's value after the type's own
        // whiteSpace processing - xs:string preserves, so "  test  " and " test "
        // are distinct keys
        string raw = XsdWhiteSpace.Apply(type.EffectiveWhiteSpace(), value);
        if (depth > MaxDepth)
            return raw;
        switch (type.variety)
        {
            case XsdVariety.Atomic:
            {
                string? canon = CanonAtomic(type, scope, raw);
                if (canon != null)
                    return canon;
                break;
            }
            case XsdVariety.List:
            {
                if (type.item == null)
                    break;
                List<string> items = XsdLexHelper.XmlFields(raw);
                // A list of length one equals its item (Datatypes 1.1 section 2.2.2)
                if (items.Count == 1)
                    return FieldKeyValueRecursive(type.item, scope, items.FirstOrNull()!, version, depth + 1);
                // The empty list is the separator alone
                if (items.Count == 0)
                    return ListSep;
                StringBuilder sb = new StringBuilder();
                foreach (var item in items)
                    sb.Append(ListSep).Append(FieldKeyValueRecursive(type.item, scope, item, version, depth + 1));
                return sb.ToString();
            }
            case XsdVariety.Union:
            {
                // The value of a union is that of the first member that accepts it
                // (Datatypes 1.1 section 2.4.1.3), read with that member's whiteSpace
                IXdmNode at = scope.IsAttribute && scope.Parent != null ? scope.Parent : scope;
                XsdSimpleType? member = XsdTypeDefinition.AcceptingMember(type, value, at, version);
                if (member != null)
                    return FieldKeyValueRecursive(member, scope, value, version, depth + 1);
                break;
            }
            default:
                break;
        }
        return raw;
    }

    /// <summary>
    /// ._fieldKeyValueRecursive from the top, with the version of the
    /// run's schema.
    /// </summary>
    private static string FieldKeyValue(XsdValidationRun run, XsdSimpleType? type, IXdmNode scope, string value)
    {
        return FieldKeyValueRecursive(type, scope, value, run.Schema.version, 0);
    }

    /// <summary>
    /// go-xslt <code>defaultedContent</code>: the key of an element field whose
    /// value a default or fixed value constraint supplies. A key-sequence holds
    /// the field's [schema actual value] (XSD 1.1 section 3.11.4; 1.0: the values
    /// of its [schema normalized value]), and for an element with neither element
    /// nor character children (white space is character children) that is not
    /// nilled, that is the value constraint of its declaration (cvc-elt.5.1).
    /// Unlike an absent attribute's default, this one counts for a keyref too:
    /// the field did select a node.
    /// </summary>
    private static string? DefaultedContentKey(XsdValidationRun run, IXdmNode node, XsdSimpleType? type)
    {
        if (!node.IsElement ||
            type == null ||
            XsdInstanceValidator.HasValueConstraintContent(node) ||
            XsdInstanceValidator.IsNilled(node))
            return null;
        XsdElementDecl? decl = run.ElementDeclOf(node);
        if (decl == null || !(decl.hasFixed || decl.hasDefault))
            return null;
        string value = decl.hasFixed ? decl.@fixed : decl.@default;
        IXdmNode scope = decl.valueConstraintScope != null ? decl.valueConstraintScope : node;
        return FieldKeyValue(run, type, scope, value);
    }

    /// <summary>
    /// go-xslt <code>fieldNilled</code>: whether a field's node is a nilled
    /// element: xsi:nil is true and the governing declaration is nillable
    /// (cvc-elt.3.2).
    /// </summary>
    private static bool IsFieldNilled(XsdValidationRun run, IXdmNode node)
    {
        if (!node.IsElement || !XsdInstanceValidator.IsNilled(node))
            return false;
        XsdElementDecl? decl = run.ElementDeclOf(node);
        return decl != null && decl.nillable;
    }

    /// <summary>
    /// go-xslt <code>allNillable</code>: whether every element particle of a name
    /// below a particle is declared nillable. Walks the particle tree iteratively.
    /// </summary>
    private static bool IsAllNillable(XsdParticle? particle, XsdName name)
    {
        if (particle == null)
            return true;
        List<XsdParticle> stack = new();
        stack.Add(particle);
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.term is XsdElementDecl decl)
            {
                if (decl.name.Equals(name) && !decl.nillable)
                    return false;
            }
            else
                if (p.term is XsdModelGroup mg)
                    stack.AddRange(mg.particles);
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>fieldOnNillable</code>: whether a key's field node is an
    /// element assessed against a nillable declaration, which
    /// cvc-identity-constraint.4.2.3 forbids whether or not the element is
    /// nilled. Key tables are built before the subtree is validated, so the
    /// declaration comes from XsdValidationRun.elementDeclOf; where it is
    /// open which one governs (the particle cannot be told, a wildcard of the
    /// model may admit the child), the answer is yes only if every candidate is
    /// nillable: a valid document must not be rejected on a guess. The types of
    /// the ancestors are those type alternatives select
    /// (XsdValidationRun.elementTypeOf).
    /// </summary>
    private static bool IsFieldOnNillable(XsdValidationRun run, IXdmNode node)
    {
        if (!node.IsElement)
            return false;
        XsdElementDecl? decl = run.ElementDeclOf(node);
        // Not assessed at all inside a skip wildcard
        if (decl == null || !decl.nillable || !run.IsICNodeVisible(node))
            return false;
        IXdmNode? parent = node.Parent;
        if (parent == null || !parent.IsElement)
            return true;
        if (run.ElementTypeOf(parent) is XsdComplexType pt)
        {
            XsdName name = XsdInstanceValidator.NameOf(node);
            ChildModel model = run.ChildModelOf(pt);
            if (model.decls.ContainsKey(name))
            {
                // Particles of one name need the same type, not the same {nillable}:
                // the child's position decides, unless its particle cannot be told
                if (model.split != null &&
                    model.split.Contains(name) &&
                    run.MatchedDecl(parent, model, node) == null &&
                    !IsAllNillable(model.particle, name))
                    return false;
                // A wildcard of the model may be what admits this child
                if (XsdInstanceValidator.MatchesAnyWildcard(model.skipWc, name))
                    return false;
                if (XsdInstanceValidator.MatchesAnyWildcard(model.laxWc, name) ||
                    XsdInstanceValidator.MatchesAnyWildcard(model.strictWc, name))
                {
                    XsdElementDecl? global = run.Schema.elements.Get(name);
                    if (global == null || !global.nillable)
                        return false;
                }
            }
        }
        return true;
    }

    /// <summary>What became of the key-sequence of a target node (go-xslt <code>tupleState</code>).</summary>
    private enum TupleState
    {
        /// <summary>A field gives no value, so the target is not in the qualified node set.</summary>
        Missing,
        /// <summary>Every field has a value.</summary>
        Complete,
        /// <summary>
        /// XSD 1.0 only: every field selects a node, so the target is in the
        /// qualified node set, but a selected element is nilled. See
        /// XsdIdentityValidator._tupleFor.
        /// </summary>
        Nilled
    }

    /// <summary>
    /// The key-sequence of a target node: its state, and the serialised tuple of
    /// a complete one.
    /// </summary>
    private sealed record Tuple(TupleState State, string? Serialized)
    {
        internal static readonly Tuple Missing = new Tuple(TupleState.Missing, null);
        internal static readonly Tuple Nilled = new Tuple(TupleState.Nilled, null);
    }

    /// <summary>
    /// go-xslt <code>tupleFor</code>: evaluate the fields against a target node.
    /// 
    /// A field that selects a nilled element has no value in either version, but
    /// the qualified node set is defined differently (section 3.11.4): XSD 1.1
    /// defines it by the length of the key-sequence, which the nilled element
    /// shortens (the target is not in it: ETupleState.MISSING). XSD 1.0
    /// asks only that each field selects exactly one element or attribute node
    /// with a simple type, and the key-sequence is the values of their [schema
    /// normalized value], which a nilled element has none of. Like go-xslt, this
    /// keeps the target in the 1.0 qualified node set with a value that equals
    /// nothing (ETupleState.NILLED); the text does not say how an absent
    /// value compares. A unique accepts it, a key fails (cvc-identity-constraint
    /// 4.2.3, its declaration is nillable), and a keyref finds no matching key
    /// (4.3).
    /// </summary>
    private static Tuple TupleFor(XsdValidationRun run, XsdIdentityConstraint constraint, IXdmNode target)
    {
        bool keyFlag = "key".Equals(constraint.kind);
        TupleState state = TupleState.Complete;
        // A key's first field on an element with a nillable declaration
        IXdmNode? nillable = null;
        // The tuple of a single field is its key, more keys are joined with
        // TUPLE_SEP; the builder is created for the second key only
        string first = "";
        StringBuilder? sb = null;
        // Set once a field gives no value: the target is not in the qualified
        // node set, but clause 3 still holds for the remaining fields
        bool missing = false;
        for (int field = 0; field < constraint.fields.Count; field++)
        {
            XsdIdentityPath fieldPath = constraint.fieldPaths[field];
            List<IXdmNode> nodes = EvalNodes(constraint.fields[field], fieldPath, target);
            // A present attribute is the only node "@a" can select, so the absent
            // ones need no lookup then
            List<DefaultedAttribute> defaulted = fieldPath != null &&
                fieldPath.IsOwnAttribute &&
                nodes.Count != 0 ? new()
                                                                                                                                                                : AbsentAttrDefaults(run, fieldPath, target);
            if (nodes.Count + defaulted.Count > 1)
                throw XsdCompiler.Invalid("cvc-identity-constraint.3", "field selects more than one node");
            if (nodes.Count != 0)
                FieldTypeOK(run, nodes.FirstOrNull()!);
            if (missing)
                continue;
            string keyText;
            if (nodes.Count == 0)
            {
                if (defaulted.Count == 0)
                {
                    missing = true;
                    continue;
                }
                // The supplied value takes the same key form as an explicit one, or
                // "test" and the defaulted "test" would never collide
                DefaultedAttribute? @default = defaulted.FirstOrNull();
                XsdAttributeUse use = @default!.Use;
                string value = use.hasDefault ? use.@default : use.@fixed;
                keyText = FieldKeyValue(run, use.decl!.type, @default.Owner, value);
            }
            else
            {
                IXdmNode? node = nodes.FirstOrNull();
                if (IsFieldNilled(run, node!))
                {
                    // The remaining fields are still evaluated: clause 3 holds for each
                    // of them, and one that selects nothing decides in 1.0
                    state = TupleState.Nilled;
                    continue;
                }
                if (keyFlag && nillable == null && IsFieldOnNillable(run, node!))
                    nillable = node;
                XsdSimpleType? type = DeclaredTypeOf(run, node!);
                string? defaultedText = DefaultedContentKey(run, node!, type);
                keyText = defaultedText != null ? defaultedText : FieldKeyValue(run, type, node!, NodeStringValue(node!));
            }
            if (field == 0)
                first = keyText;
            else
            {
                if (sb == null)
                    sb = new StringBuilder(first);
                sb.Append(TupleSep).Append(keyText);
            }
        }
        if (missing)
            return Tuple.Missing;
        if (state == TupleState.Nilled)
            return run.IsXsd11 ? Tuple.Missing : Tuple.Nilled;
        // Reported only for a complete tuple: the clause is about the members of
        // the qualified node set, and a target with a field missing is none
        // (4.2.1 is what it violates)
        if (nillable != null)
            throw XsdCompiler.Invalid("cvc-identity-constraint.4.2.3", "key " +
                constraint.name +
                ": a field selects element " +
                XsdInstanceValidator.NameOf(nillable) +
                ", which is declared nillable");
        return new Tuple(TupleState.Complete, sb == null ? first : sb.ToString());
    }

    /// <summary>
    /// go-xslt <code>buildKeyTable</code>: evaluate a key/unique constraint at a
    /// scope element, checking uniqueness (and, for a key, that every selected
    /// target has all fields, none of them an element whose declaration is
    /// nillable).
    /// </summary>
    internal static KeyTable BuildKeyTable(XsdValidationRun run, XsdIdentityConstraint constraint, IXdmNode scope)
    {
        List<IXdmNode> targets = run.IcFilter(EvalNodes(constraint.selector!, constraint.selectorPath, scope));
        KeyTable table = new KeyTable();
        foreach (var target in targets)
        {
            Tuple tuple = TupleFor(run, constraint, target);
            if (tuple.State != TupleState.Complete)
            {
                if ("key".Equals(constraint.kind))
                {
                    if (tuple.State == TupleState.Nilled)
                        throw XsdCompiler.Invalid("cvc-identity-constraint.4.2.3", "key " + constraint.name + ": a field selects a nilled element");
                    throw XsdCompiler.Invalid("cvc-identity-constraint.4.2.1", "key " + constraint.name + ": a field is missing or nilled");
                }
                continue; // unique: a tuple without all its values equals no other
            }
            if (!table.Add(tuple.Serialized!))
                throw XsdCompiler.Invalid("cvc-identity-constraint.4.1", "duplicate key/unique value for " + constraint.name);
        }
        return table;
    }

    /// <summary>
    /// Whether the node table of a keyref's scope element has an entry for a
    /// key-sequence that its own table of the referenced constraint does not
    /// hold, from the tables of the scope elements below it (XSD 1.1 section
    /// 3.11.5, the same in 1.0). The table of an element holds its own entries
    /// and those of the tables of its children whose key-sequence no other child
    /// and no own entry has: an entry of a child conflicts with that of another
    /// child, and only an own entry survives a conflict. So an element has an
    /// entry if its own table holds the key-sequence or exactly one child has
    /// one. Decided bottom-up over the elements between the scope elements and
    /// the keyref's scope element, deepest first, iteratively.
    /// </summary>
    private static bool IsHandedUp(IXdmNode scope, List<IXdmNode> hosts)
    {
        // One table with the key-sequence: nothing it could conflict with
        if (hosts.Count == 1)
            return true;
        HashSet<IXdmNode> own = new(hosts);
        // The elements on the paths from the hosts up to the scope element (which
        // is left out), with their depth below it
        Dictionary<IXdmNode, int> depths = new();
        foreach (var host in hosts)
        {
            int length = 0;
            for (IXdmNode? cur = host; cur != null && cur != scope; cur = cur.Parent)
                length++;
            int depth = length;
            for (IXdmNode? cur = host; cur != null && cur != scope && !depths.ContainsKey(cur); cur = cur.Parent)
                depths[cur] = (depth--);
        }
        List<IXdmNode> nodes = new(depths.KeySet());
        nodes.Sort((a, b) => depths.GetValueOrDefault(b).CompareTo(depths.GetValueOrDefault(a)));
        // The number of children with an entry, per element
        Dictionary<IXdmNode, int[]> counts = new();
        int scopeCount = 0;
        foreach (var node in nodes)
        {
            int[]? count = counts.GetValueOrDefault(node);
            if (own.Contains(node) || (count != null && count[0] == 1))
            {
                IXdmNode? parent = node.Parent;
                if (parent == scope)
                    scopeCount++;
                else
                    if (parent != null)
                        counts.ComputeIfAbsent(parent, k => new int[1])[0]++;
            }
        }
        return scopeCount == 1;
    }

    /// <summary>
    /// go-xslt <code>checkKeyref</code>: verify that each complete keyref tuple
    /// has an entry in the node table of the referenced key/unique constraint at
    /// the scope element (cvc-identity-constraint.4.3): its own table, or one
    /// handed up from the scope elements of the constraint below it.
    /// </summary>
    internal static void CheckKeyref(XsdValidationRun run, XsdIdentityConstraint constraint, IXdmNode scope, Dictionary<XsdName, KeyTable> scopes, int firstRecorded)
    {
        KeyTable? @ref = scopes.GetValueOrDefault(constraint.refer);
        List<IXdmNode> targets = run.IcFilter(EvalNodes(constraint.selector!, constraint.selectorPath, scope));
        // The scope elements below with a table holding each key-sequence, built
        // on the first tuple the own table does not hold
        Dictionary<string, List<IXdmNode>>? below = null;
        foreach (var target in targets)
        {
            Tuple tuple = TupleFor(run, constraint, target);
            if (tuple.State == TupleState.Missing)
                continue;
            // A nilled field (1.0) leaves the target in the qualified node set with
            // a key-sequence that no entry of the table equals
            bool found = false;
            if (tuple.State == TupleState.Complete)
            {
                if (@ref != null && @ref.Contains(tuple.Serialized!))
                    found = true;
                else
                {
                    if (below == null)
                    {
                        below = new();
                        foreach (var recorded in run.GetRecordedKeyTables(constraint.refer, firstRecorded))
                            if (recorded.Host != scope)
                                foreach (var tupleText in recorded.Table.Tuples())
                                {
                                    List<IXdmNode> hosts2 = below.ComputeIfAbsent(tupleText, k => new());
                                    // An element validated twice has one table
                                    if (!hosts2.Contains(recorded.Host))
                                        hosts2.Add(recorded.Host);
                                }
                    }
                    List<IXdmNode>? hosts = tuple.Serialized == null ? null : below.GetValueOrDefault(tuple.Serialized);
                    found = hosts != null && IsHandedUp(scope, hosts);
                }
            }
            if (!found)
                throw XsdCompiler.Invalid("cvc-identity-constraint.4.3", "keyref " + constraint.name + " has no matching key");
        }
    }
}
