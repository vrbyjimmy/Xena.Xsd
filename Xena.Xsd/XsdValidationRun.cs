// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The per-call state of one instance validation (go-xslt keeps it in a
/// per-call shallow copy of <code>Schema</code>: <code>ids</code>,
/// <code>typeCache</code>, <code>childModels</code>, <code>unassessed</code>,
/// <code>unparsed</code> and the node annotation maps). The XsdSchema
/// itself is never changed by a validation. Nodes and components compare by
/// identity, so the maps are identity based like go-xslt's pointer maps.
/// </summary>
sealed class XsdValidationRun
{
    /// <summary>
    /// How deep the validation walk follows nested instance elements on the
    /// calling thread. Every level costs six Java frames: about 2.3 kilobytes
    /// interpreted, more than 5 while the JIT has only compiled the walk with
    /// profiling, so 50 levels fit a 512 KB stack with a margin. go-xslt relies
    /// on its growable stack here, so a deeper document is validated on a thread
    /// with a big stack
    /// (.MAX_DEPTH_BIG_STACK, see
    /// XsdInstanceValidator.validateRoot); a deeper one still ends in
    /// XsdUnsupportedException, never in a stack overflow.
    /// </summary>
    internal const int MaxDepth = 50;

    /// <summary>The depth bound on a thread with a big stack (the parser's own limit is 10,000).</summary>
    internal const int MaxDepthBigStack = 20_000;

    /// <summary>How far .noteIDValues follows a union that contains itself.</summary>
    private const int MaxIdUnionDepth = 64;

    /// <summary>
    /// The static, per-complex-type part of the child validation (go-xslt
    /// <code>childModel</code>): what would otherwise be recomputed for every
    /// element of the instance.
    /// </summary>
    internal sealed class ChildModel
    {
        internal readonly XsdParticle? particle;
        internal readonly XsdOpenContent? openContent;
        /// <summary>The type's effective assertions (1.1).</summary>
        internal List<XsdAssertion> asserts = new();
        internal Dictionary<XsdName, XsdElementDecl> decls = new();
        /// <summary>
        /// The names whose declaration in .m_aDecls need not be the one
        /// governing a child (XsdDeclAttribution); <code>null</code> for
        /// nearly every model, where the lookup by name is the answer.
        /// </summary>
        internal HashSet<XsdName>? split;
        /// <summary>The automaton of the model, built when the children of one must be followed.</summary>
        internal XsdExplain.Nfa? nfa;
        internal bool nfaTried;
        /// <summary>
        /// Whether the model has a wildcard particle as well as element particles,
        /// which may compete (see XsdExplain.hasValidationPath).
        /// </summary>
        internal bool elementsAndWildcards;
        /// <summary>The exact automaton of the model for the validation-path, built on first use.</summary>
        internal XsdExplain.Nfa? pathNfa;
        internal bool pathNfaTried;
        internal Dictionary<XsdName, List<string>> fixedsByName = new();
        internal readonly List<XsdWildcard> skipWc = new();
        internal readonly List<XsdWildcard> laxWc = new();
        internal readonly List<XsdWildcard> strictWc = new();

        /// <summary>
        /// Create a child model with empty declaration, fixed value and wildcard
        /// tables, which the caller fills.
        /// </summary>
        internal ChildModel(XsdParticle? particle, XsdOpenContent? openContent)
        {
            this.particle = particle;
            this.openContent = openContent;
        }

        /// <summary>Put a wildcard into the list of its processContents.</summary>
        internal void AddWildcard(XsdWildcard wildcard)
        {
            switch (wildcard.process)
            {
                case XsdWildcard.ProcessSkip:
                    this.skipWc.Add(wildcard);
                    break;
                case XsdWildcard.ProcessLax:
                    this.laxWc.Add(wildcard);
                    break;
                default:
                    this.strictWc.Add(wildcard);
                    break;
            }
        }
    }

    /// <summary>The element and the node an ID value is bound to (go-xslt <code>idBinding</code>).</summary>
    private sealed record IdBinding(IXdmNode El, IXdmNode Src)
    {}

    /// <summary>An attribute a value constraint supplied (go-xslt <code>defaultAttr</code>).</summary>
    internal sealed record DefaultAttr(XsdName Name, string Value, IXsdType? Type)
    {}

    /// <summary>The key/unique table of one scope element (see .recordKeyTable).</summary>
    internal sealed record RecordedTable(IXdmNode Host, XsdIdentityValidator.KeyTable Table)
    {}

    /// <summary>
    /// The content a value constraint supplied to an element without character
    /// or element children (cvc-elt.5.1), and the simple type it was validated
    /// against.
    /// </summary>
    internal sealed record DefaultContent(string Value, XsdSimpleType Type)
    {}

    private readonly XsdSchema schema;
    private readonly IXdmNode? document;

    private Dictionary<XsdComplexType, ChildModel> childModels = new();
    private Dictionary<string, IdBinding> bound = new();
    private readonly List<string> refs = new();
    private Dictionary<IXdmNode, IXsdType?> typeCache = new();
    private readonly HashSet<IXdmNode> unassessed = new();
    /*
      * The parent asked for last by elementDeclOf, its child elements and the
      * declarations attributed to them (null slots: by name).
      */
    private IXdmNode? posParent;
    private List<IXdmNode>? posKids;
    private XsdElementDecl[]? posDecls;

    /*
      * The node tables handed up to a keyref (XSD 1.1 section 3.11.5): the
      * number of open elements with a keyref per referenced constraint name, and
      * the key/unique tables built below them per name, in the order their scope
      * elements were entered.A list is dropped when the last keyref referring to
      * it closes; nothing is recorded for a name no open keyref refers to.
      */
    private Dictionary<XsdName, int[]> openRefers = new();
    private Dictionary<XsdName, List<RecordedTable>> recordedTables = new();

    private XsdErrorCollector? collector;
    private bool elementScope;
    private bool lenientEntities;
    private int depth;
    private int maxDepth = MaxDepth;

    /*
      * The node annotation maps of phase V6 (ValidateNode annotates a caller's
      * tree). null while nothing records them, which is the case on the string
      * Validate path.
      */
    private Dictionary<IXdmNode, IXsdType>? nodeTypes;
    private Dictionary<IXdmNode, XsdElementDecl>? nodeDecls;
    private HashSet<IXdmNode>? nodeNilled;
    private Dictionary<IXdmNode, List<DefaultAttr>>? nodeDefaults;
    private Dictionary<IXdmNode, DefaultContent>? nodeDefaultContent;
    /*
      * The types simple-typed nodes validated against, for the typed view of XSD
      * 1.1 assertions.null unless the schema has assertions.
      */
    private Dictionary<IXdmNode, XsdSimpleType>? assertTypes;
    /*
      * The number of open elements whose complex type has assertions.While it is
      * zero, nothing recorded in m_aAssertTypes can be read again.
      */
    private int openAssertedElements;
    private XsdBridge? assertBridge;
    /*
      * The schema types of the assertion trees of this run by pair of types, so
      * that all nodes with the same pair share one immutable annotation instead
      * of deriving it again per node.
      */
    private Dictionary<XsdBridge.TypeKey, XdmSchemaType>? assertSchemaTypes;
    /*
      * The schema normalised values of the elements with simple content whose
      * value constraint supplied it (cvc-elt 5.1), for $value and the assertion
      * tree.Recorded only while an element with assertions is open, emptied with
      * m_aAssertTypes, created on first use.
      */
    private Dictionary<IXdmNode, string>? suppliedText;

    /// <summary>
    /// Create a run without an instance document, so no unparsed entity is
    /// known.
    /// </summary>
    internal XsdValidationRun(XsdSchema schema)
        : this(schema, null)
    {
    }

    internal XsdValidationRun(XsdSchema schema, IXdmNode? document)
    {
        this.schema = schema;
        this.document = document;
        if (schema.IsXsd11 && schema.hasAsserts)
        {
            // Recorded only where an assertion tree can ever read them. The default
            // attributes are part of the element an assertion sees, on every path
            this.assertTypes = new();
            this.nodeDefaults = new();
        }
    }

    /// <summary>
    /// Collect all errors instead of stopping at the first one (go-xslt
    /// <code>Schema.coll</code>, set on the string <code>Validate</code> path
    /// only; the in-place path of the bridge keeps its first-error behaviour).
    /// </summary>
    internal void SetCollector(XsdErrorCollector collector)
    {
        this.collector = collector;
    }


    internal XsdErrorCollector? Collector => this.collector;

    internal bool IsCollecting => this.collector != null;

    internal int Collected()
    {
        return this.collector == null ? 0 : this.collector.Count;
    }

    /// <summary>
    /// Withdraw the errors recorded after a .collected() reading (go-xslt
    /// <code>uncollect</code>; see the skip-wildcard excuse of the children
    /// check).
    /// </summary>
    internal void Uncollect(int collected)
    {
        if (this.collector != null)
            this.collector.Truncate(collected);
    }

    /// <summary>
    /// Open an element with a keyref: from now on the tables of the constraint it
    /// refers to are recorded by .recordKeyTable until the matching
    /// .closeKeyrefHost.
    /// </summary>
    internal int OpenKeyrefHost(XsdName refer)
    {
        this.openRefers.ComputeIfAbsent(refer, k => new int[1])[0]++;
        List<RecordedTable>? tables = this.recordedTables.GetValueOrDefault(refer);
        return tables == null ? 0 : tables.Count;
    }

    /// <summary>
    /// Close an element with a keyref opened by .openKeyrefHost; with the
    /// last one referring to the name, its recorded tables are dropped.
    /// </summary>
    internal void CloseKeyrefHost(XsdName refer)
    {
        int[]? count = this.openRefers.GetValueOrDefault(refer);
        if (count != null && --count[0] <= 0)
        {
            this.openRefers.Remove(refer);
            this.recordedTables.Remove(refer);
        }
    }

    /// <summary>
    /// Record the key/unique table of a scope element if an open keyref refers
    /// to its constraint (see .openKeyrefHost).
    /// </summary>
    internal void RecordKeyTable(XsdName name, IXdmNode host, XsdIdentityValidator.KeyTable table)
    {
        if (this.openRefers.ContainsKey(name))
            this.recordedTables.ComputeIfAbsent(name, k => new()).Add(new RecordedTable(host, table));
    }


    internal List<RecordedTable> GetRecordedKeyTables(XsdName name, int from)
    {
        List<RecordedTable>? tables = this.recordedTables.GetValueOrDefault(name);
        if (tables == null || from >= tables.Count)
            return new();
        return new(tables.SubList(from, tables.Count));
    }


    internal XsdSchema Schema => this.schema;

    internal bool IsXsd11 => this.schema.IsXsd11;

    /// <summary>
    /// go-xslt <code>idTable.elementScope</code>: suppress the cvc-id.2
    /// uniqueness conflict (ID/IDREF are document-level constraints).
    /// </summary>
    internal void SetElementScope(bool elementScope)
    {
        this.elementScope = elementScope;
    }

    /// <summary>
    /// go-xslt <code>lenientEntities</code>: drop the XSD 1.1 rule that an
    /// ENTITY value must name an unparsed entity.
    /// </summary>
    internal void SetLenientEntities(bool lenientEntities)
    {
        this.lenientEntities = lenientEntities;
    }

    /// <summary>Enable recording of the type annotations of validated nodes.</summary>
    internal void EnableNodeTypes()
    {
        if (this.nodeTypes == null)
            this.nodeTypes = new();
    }

    /// <summary>Enable recording of the element declarations validated elements were assessed against.</summary>
    internal void EnableNodeDeclarations()
    {
        if (this.nodeDecls == null)
            this.nodeDecls = new();
    }

    /// <summary>Enable recording of the [nilled] property of validated elements.</summary>
    internal void EnableNodeNilled()
    {
        if (this.nodeNilled == null)
            this.nodeNilled = new();
    }

    /// <summary>
    /// Enable recording of the attributes and the element content value
    /// constraints supplied.
    /// </summary>
    internal void EnableNodeDefaults()
    {
        if (this.nodeDefaults == null)
            this.nodeDefaults = new();
        if (this.nodeDefaultContent == null)
            this.nodeDefaultContent = new();
    }


    internal Dictionary<IXdmNode, XsdElementDecl>? NodeDeclarations => this.nodeDecls;


    internal Dictionary<IXdmNode, IXsdType>? NodeTypes => this.nodeTypes;


    internal HashSet<IXdmNode>? NodeNilled => this.nodeNilled;


    internal Dictionary<IXdmNode, List<DefaultAttr>>? NodeDefaults => this.nodeDefaults;


    internal Dictionary<IXdmNode, DefaultContent>? NodeDefaultContent => this.nodeDefaultContent;

    internal void SetMaxDepth(int maxDepth)
    {
        this.maxDepth = maxDepth;
    }

    /// <summary>Enter one more level of nested instance elements.</summary>
    internal void EnterElement()
    {
        if (++this.depth > maxDepth)
            throw new XsdUnsupportedException("instance elements nested deeper than " + this.maxDepth + " levels");
    }

    /// <summary>Leave a level entered with .enterElement().</summary>
    internal void LeaveElement()
    {
        this.depth--;
    }

    /// <summary>
    /// Record the element declaration an element is assessed against. Does
    /// nothing unless declarations are recorded (see
    /// .enableNodeDeclarations()).
    /// </summary>
    internal void NoteNodeDeclaration(IXdmNode element, XsdElementDecl decl)
    {
        if (this.nodeDecls != null)
            this.nodeDecls[element] = decl;
    }

    /// <summary>
    /// go-xslt <code>noteNodeType</code>: record the type a node was assessed
    /// with, for the write-back of an in-place validation. Does nothing unless
    /// node types are recorded (see .enableNodeTypes()), or if the node
    /// or the type is <code>null</code>.
    /// </summary>
    internal void NoteNodeType(IXdmNode? node, IXsdType? type)
    {
        if (this.nodeTypes == null || node == null || type == null)
            return;
        this.nodeTypes[node] = type;
    }

    /// <summary>
    /// go-xslt <code>noteNodeNilled</code>: record that an element is nilled.
    /// Does nothing unless nilled elements are recorded (see
    /// .enableNodeNilled()), or if the node is <code>null</code>.
    /// </summary>
    internal void NoteNodeNilled(IXdmNode? node)
    {
        if (this.nodeNilled == null || node == null)
            return;
        this.nodeNilled.Add(node);
    }

    /// <summary>
    /// go-xslt <code>noteDefaultAttr</code>: record an attribute that a default
    /// or fixed value constraint supplies on an element that omits it, for the
    /// write-back of an in-place validation and for the assertion tree. Does
    /// nothing unless defaults are recorded (see .enableNodeDefaults();
    /// a 1.1 schema with assertions records them from the start), or if the
    /// element is <code>null</code>.
    /// </summary>
    internal void NoteDefaultAttr(IXdmNode? element, XsdName name, string value, IXsdType? type)
    {
        if (this.nodeDefaults == null || element == null)
            return;
        this.nodeDefaults.ComputeIfAbsent(element, k => new())
                                      .Add(new DefaultAttr(name, value, type));
    }

    /// <summary>
    /// Record the content that a default or fixed value constraint supplies to an
    /// element without character or element children, for the write-back of an
    /// in-place validation. Does nothing unless recorded (see
    /// .enableNodeDefaults()).
    /// </summary>
    internal void NoteDefaultContent(IXdmNode element, string value, XsdSimpleType type)
    {
        if (this.nodeDefaultContent == null)
            return;
        this.nodeDefaultContent[element] = new DefaultContent(value, type);
    }

    internal bool IsAssertTypesRecorded => this.assertTypes != null;

    /// <summary>
    /// Note that the validation of an element whose complex type has assertions
    /// starts. Its assertions read the types recorded for its subtree, so they
    /// are kept until .leaveComplexElement was called for it.
    /// </summary>
    internal void EnterAssertedElement()
    {
        this.openAssertedElements++;
    }

    /// <summary>
    /// Note that the validation of an element against a complex type ended (go-xslt
    /// <code>validateComplex</code>, <code>assertOpen</code>). The recorded types
    /// of simple-typed nodes are read only by the assertions of an open element
    /// (for its subtree, after its content was validated), so while no element
    /// with assertions is open, nothing recorded so far can be read again and the
    /// record is emptied. It then stays at the size of the largest asserted
    /// subtree instead of growing by one entry per simple-typed node of the
    /// instance.
    /// </summary>
    internal void LeaveComplexElement(bool asserted)
    {
        if (asserted)
            this.openAssertedElements--;
        // Fast path: nothing to empty while an asserted element is open, or when
        // nothing was recorded since the last emptying
        if (this.openAssertedElements == 0)
        {
            if (this.assertTypes != null && this.assertTypes.Count != 0)
                this.assertTypes.Clear();
            if (this.suppliedText != null && this.suppliedText.Count != 0)
                this.suppliedText.Clear();
        }
    }

    /// <summary>
    /// go-xslt <code>noteSuppliedText</code>: records that the value constraint of
    /// a declaration supplied the simple content of an element, for the
    /// assertions of the elements open around it and its own (XSD 1.1 3.13.4.1:
    /// <code>$value</code> is the [schema actual value], and the assertion tree
    /// holds the value as a text node, XDM 6.2.4).
    /// </summary>
    internal void NoteSuppliedText(XsdElementDecl? decl, IXdmNode element)
    {
        // Fast path: nothing is recorded while no element with assertions is open,
        // and few declarations have a value constraint
        if (this.openAssertedElements == 0 || decl == null || !(decl.hasFixed || decl.hasDefault))
            return;
        if (XsdInstanceValidator.HasValueConstraintContent(element))
            return;
        if (this.suppliedText == null)
            this.suppliedText = new();
        this.suppliedText[element] = XsdInstanceValidator.ConstraintText(this, decl, element);
    }


    internal string? GetSuppliedText(IXdmNode element)
    {
        return this.suppliedText == null ? null : this.suppliedText.GetValueOrDefault(element);
    }

    /// <summary>
    /// go-xslt <code>annotateAssertType</code>: records the type a simple-typed
    /// node validated against for the typed view of later XSD 1.1 assertion
    /// evaluations. Unions are resolved when the assertion tree is built.
    /// Nothing is recorded while no element with assertions is open: the
    /// assertion trees read only the types of the subtree of an open asserted
    /// element, all recorded after .enterAssertedElement for it.
    /// </summary>
    internal void AnnotateAssertType(IXdmNode? node, XsdSimpleType? type)
    {
        // Fast path: while no element with assertions is open, nothing recorded
        // now would ever be read (see leaveComplexElement)
        if (this.assertTypes == null ||
            this.openAssertedElements == 0 ||
            node == null ||
            type == null ||
            type == XsdSimpleType.Absent)
            return;
        this.assertTypes[node] = type;
    }


    internal XsdSimpleType? GetAssertType(IXdmNode node)
    {
        return this.assertTypes == null ? null : this.assertTypes.GetValueOrDefault(node);
    }

    /// <summary>
    /// The schema type a node of an assertion tree is annotated with: the type
    /// its value validated against and, for a union, the member that accepted the
    /// value. The union member is resolved for every call, as it depends on the
    /// value; the schema type of a pair of types is created once per run and then
    /// shared, as <code>XdmSchemaType</code> is immutable and derived from the two
    /// types only.
    /// </summary>
    internal XdmSchemaType GetAssertSchemaType(XsdSimpleType type, string value, IXdmNode at)
    {
        if (this.assertBridge == null)
        {
            this.assertBridge = new XsdBridge(this.schema);
            this.assertSchemaTypes = new();
        }
        XsdSimpleType valueType = type;
        if (type.variety == XsdVariety.Union)
        {
            XsdSimpleType? member = XsdTypeDefinition.AcceptingMember(type, value, at, this.schema.version);
            if (member != null)
                valueType = member;
        }
        XsdBridge bridge = this.assertBridge;
        return this.assertSchemaTypes!.ComputeIfAbsent(new XsdBridge.TypeKey(type, valueType), k => XdmSchemaType.Of(bridge.DefinitionOf(k.Type), bridge.DefinitionOf(k.ValueType)));
    }

    /// <summary>
    /// go-xslt <code>markUnassessed</code>: a subtree absorbed by a skip wildcard
    /// (identity constraints must not select into it; 1.1 only).
    /// </summary>
    internal void MarkUnassessed(IXdmNode element)
    {
        if (IsXsd11)
            this.unassessed.Add(element);
    }

    /// <summary>
    /// go-xslt <code>idTable.bindID</code>: record that an element carries an ID
    /// with the given value, sourced from a node (the attribute node, or the
    /// element itself for content IDs). The same source repeating a value is
    /// never a conflict. Beyond that, 1.1 tolerates two bindings of one value on
    /// the same element; 1.0 keeps strict document-wide uniqueness.
    /// </summary>
    private void BindID(string value, IXdmNode element, IXdmNode source)
    {
        IdBinding? prev = this.bound.GetValueOrDefault(value);
        if (prev != null && prev.Src != source && !this.elementScope)
            if (!IsXsd11 || prev.El != element)
                throw XsdCompiler.Invalid("cvc-id.2", "duplicate ID value " + XsdLexHelper.Quote(value));
        this.bound[value] = new IdBinding(element, source);
    }

    /// <summary>
    /// go-xslt <code>idTable.check</code>: resolve the collected IDREF values
    /// against the bound IDs.
    /// </summary>
    internal void CheckIDRefs()
    {
        foreach (string @ref in this.refs)
            if (!this.bound.ContainsKey(@ref))
                throw XsdCompiler.Invalid("cvc-id.1", "IDREF " + XsdLexHelper.Quote(@ref) + " does not match any ID");
    }

    private bool IsUnparsedEntity(string name)
    {
        return this.document != null && this.document.GetUnparsedEntity(name) != null;
    }

    /// <summary>
    /// Recursive worker of .noteIDValues. For an atomic type whose
    /// primitive is xs:ID the collapsed value is bound to <code>aBind</code>
    /// (nothing happens without one), for xs:IDREF it is recorded for
    /// .checkIDRefs(), and for xs:ENTITY in 1.1 (unless lenient) it must
    /// name an unparsed entity of the instance document. Other atomic types are
    /// ignored without touching the value. A list is handled per item token with
    /// its item type; a union by the first member type the value validates
    /// against (without namespace context), if any.
    /// </summary>
    private void NoteIDValuesImpl(XsdSimpleType? type, string value, IXdmNode? bind, IXdmNode source, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null || depth > MaxIdUnionDepth)
            return;
        switch (type.variety)
        {
            case XsdVariety.Atomic:
            {
                AtomicType prim = type.CachedPrim;
                if (prim != AtomicType.Id && prim != AtomicType.IdRef && prim != AtomicType.Entity)
                    return; // (and spare collapsing a value that may be megabytes long)
                        string v = XsdWhiteSpace.Apply(XsdWhiteSpace.Collapse, value);
                if (prim == AtomicType.Id)
                {
                    if (bind != null) // root-content ID: nothing to bind to
                        BindID(v, bind, source);
                }
                else
                    if (prim == AtomicType.IdRef)
                        this.refs.Add(v);
                    else
                    {
                        // ENTITY: 1.1 enforces that the value names an unparsed entity
                        // declared in the instance's DTD
                        if (IsXsd11 && !this.lenientEntities && !IsUnparsedEntity(v))
                            throw XsdCompiler.Invalid("cvc-datatype-valid", XsdLexHelper.Quote(v) + " does not name an unparsed entity");
                    }
                return;
            }
            case XsdVariety.List:
            {
                if (type.item == null)
                    return;
                // Recurse per item token: the item type may itself be a union whose
                // members carry ID/IDREF
                foreach (var token in XsdLexHelper.XmlFields(value))
                    NoteIDValuesImpl(type.item, token, bind, source, depth + 1);
                return;
            }
            default:
            {
                // The value belongs to the first member type it validates against;
                // only that member decides whether it is an ID or an IDREF
                foreach (var member in type.members)
                {
                    // Fast path: a member whose primitive refuses the lexical is skipped
                    // without an exception
                    if (XsdSimpleTypeValidator.IsLexicallyRefused(member, value, this.schema.version))
                        continue;
                    bool valid = true;
                    try
                    {
                        XsdSimpleTypeValidator.Validate(member, value, this.schema.version);
                    }
                    catch (XsdInvalidException)
                    {
                        valid = false;
                    }
                    if (valid)
                    {
                        NoteIDValuesImpl(member, value, bind, source, depth + 1);
                        return;
                    }
                }
                return;
            }
        }
    }

    /// <summary>
    /// go-xslt <code>noteIDValues</code>: record the ID / IDREF values a
    /// validated simple value carries, so the document-level ID/IDREF binding can
    /// be checked once the whole instance has been assessed.
    /// </summary>
    internal void NoteIDValues(XsdSimpleType? type, string value, IXdmNode? bind, IXdmNode source)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Fast path: the cache tells that a value of the type carries no ID,
        // IDREF or ENTITY, which is the answer for nearly every value
        if (type == null || (type.validationCache != null && !type.validationCache.IdLike))
            return;
        NoteIDValuesImpl(type, value, bind, source, 0);
    }

    /// <summary>
    /// Collect the fixed values per element name and the wildcards by
    /// processContents of a content model (go-xslt
    /// <code>collectFixedsByName</code> and <code>collectWildcards</code>),
    /// iteratively; a group reached through several references is visited once.
    /// </summary>
    private static void CollectModel(ChildModel model)
    {
        if (model.particle == null)
            return;
        HashSet<XsdModelGroup> seen = new();
        List<XsdParticle> stack = new();
        stack.Add(model.particle);
        while (stack.Count != 0)
        {
            XsdParticle particle = stack.RemoveLast();
            if (particle.term is XsdElementDecl decl)
            {
                if (decl.hasFixed)
                    model.fixedsByName.ComputeIfAbsent(decl.name, k => new()).Add(decl.@fixed);
            }
            else
                if (particle.term is XsdWildcard wc)
                {
                    model.AddWildcard(wc);
                    model.elementsAndWildcards = true;
                }
                else
                    if (particle.term is XsdModelGroup mg && seen.Add(mg))
                        for (int i = mg.particles.Count - 1; i >= 0; i--)
                            stack.Add(mg.particles[i]);
        }
    }

    /// <summary>go-xslt <code>childModelOf</code>.</summary>
    internal ChildModel ChildModelOf(XsdComplexType type)
    {
        ChildModel? cached = this.childModels.GetValueOrDefault(type);
        if (cached != null)
            return cached;
        ChildModel ret = new ChildModel(this.schema.EffectiveParticle(type), this.schema.EffectiveOpenContent(type));
        XsdSchema.ContentDecls(ret.particle, ret.decls);
        if (ret.decls.Count != 0)
            ret.split = XsdDeclAttribution.SplitNames(this.schema, ret.particle, ret.decls);
        CollectModel(ret);
        ret.elementsAndWildcards = ret.elementsAndWildcards && ret.decls.Count != 0;
        // Children admitted by the open-content wildcard are assessed per its
        // processContents, exactly like model wildcards
        if (ret.openContent != null && ret.openContent.wildcard != null)
            ret.AddWildcard(ret.openContent.wildcard);
        if (IsXsd11 && this.schema.hasAsserts)
            ret.asserts = XsdAssertions.EffectiveAsserts(type);
        this.childModels[type] = ret;
        return ret;
    }

    /// <summary>
    /// go-xslt <code>elementTypeOf</code>: resolve the type governing an element
    /// node, walking the ancestor chain down from the document element
    /// (iteratively; the result is cached per node): the type of its declaration,
    /// unless xsi:type names another one or, in XSD 1.1, a type alternative
    /// selects one.
    /// </summary>
    internal IXsdType? ElementTypeOf(IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // One lookup for the common case of a resolved type; a cached null (no
        // type could be determined) needs the second
        IXsdType? cached = this.typeCache.GetValueOrDefault(element);
        if (cached != null || this.typeCache.ContainsKey(element))
            return cached;
        // The uncached ancestors up to the first cached one, innermost first
        List<IXdmNode> chain = new();
        IXdmNode? cur = element;
        while (cur != null && cur.IsElement && !this.typeCache.ContainsKey(cur))
        {
            chain.Add(cur);
            cur = cur.Parent;
        }
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            IXdmNode el = chain[i];
            XsdName name = XsdInstanceValidator.NameOf(el);
            XsdElementDecl? decl = null;
            IXdmNode? parent = el.Parent;
            if (parent != null && parent.IsElement && this.typeCache.GetValueOrDefault(parent) is XsdComplexType pt)
                decl = ChildModelOf(pt).decls.GetValueOrDefault(name)!;
            if (decl == null)
            {
                // The document element, a substitution-group member, or a child
                // admitted by a lax wildcard (whose own global declaration governs,
                // as in validateChildren) - and the same fallback keeps the walk
                // going when an ancestor is itself unresolvable
                decl = this.schema.elements.Get(name)!;
            }
            IXsdType? type = decl == null ? null : decl.type;
            // An xsi:type on the instance overrides the declared type
            string? xsiType = XsdNodes.AttrNS(el, XsdConstants.NsXsi, "type");
            if (xsiType != null)
                try
                {
                    type = XsdInstanceValidator.ResolveInstanceType(this, el, xsiType);
                }
                catch (XsdInvalidException)
                {
                    // keeps the declared type
                }
            else
                if (decl != null && IsXsd11 && decl.alternatives.Count != 0)
                {
                    // Otherwise the type a type alternative selects governs it (XSD 1.1
                    // section 3.3.4.1, the selected type definition), and so the types
                    // below it
                    try
                    {
                        IXsdType? alternative = XsdAssertions.SelectAlternativeType(this, decl, el);
                        if (alternative != null)
                            type = alternative;
                    }
                    catch (Exception ex) when (ex is XsdInvalidException || ex is XsdUnsupportedException)
                    {
                        // keeps the declared type; the validation of the element reports it
                    }
                }
            this.typeCache[el] = type;
        }
        return this.typeCache.GetValueOrDefault(element);
    }

    /// <summary>
    /// go-xslt <code>matchedDecls</code>: the declaration attributed to a child
    /// of a parent by the particle it matched (XsdDeclAttribution). The
    /// last parent's attribution is kept for its other children.
    /// </summary>
    internal XsdElementDecl? MatchedDecl(IXdmNode parent, ChildModel model, IXdmNode element)
    {
        if (this.posParent != parent)
        {
            List<IXdmNode> kids = new();
            int count = parent.ChildCount;
            for (int i = 0; i < count; i++)
            {
                IXdmNode kid = parent.GetChildAtIndex(i);
                if (kid.IsElement)
                    kids.Add(kid);
            }
            XsdElementDecl[] decls = new XsdElementDecl[kids.Count];
            XsdDeclAttribution.AttributeDecls(this.schema, model, kids, decls);
            this.posParent = parent;
            this.posKids = kids;
            this.posDecls = decls;
        }
        for (int i = 0; i < this.posKids!.Count; i++)
            if (this.posKids[i] == element)
                return this.posDecls![i];
        return null;
    }

    /// <summary>
    /// go-xslt <code>elementDeclOf</code>: the declaration governing an element
    /// node, resolved before its parent's content has been validated (identity
    /// constraints are evaluated first). It is the declaration of its name in
    /// the content model of its parent's type (.elementTypeOf); where
    /// that model has several declarations of the name that are not
    /// interchangeable, the one of the particle the element matched, if that can
    /// be told. Otherwise, the global declaration of the name.
    /// </summary>
    internal XsdElementDecl? ElementDeclOf(IXdmNode element)
    {
        XsdName name = XsdInstanceValidator.NameOf(element);
        IXdmNode? parent = element.Parent;
        if (parent != null && parent.IsElement && ElementTypeOf(parent) is XsdComplexType pt)
        {
            ChildModel model = ChildModelOf(pt);
            XsdElementDecl? decl = model.decls.GetValueOrDefault(name);
            if (decl != null)
            {
                // Fast path: one declaration of the name, or several alike
                if (model.split == null || !model.split.Contains(name))
                    return decl;
                XsdElementDecl? matched = MatchedDecl(parent, model, element);
                return matched != null ? matched : decl;
            }
        }
        // The document element, a substitution-group member, or a child admitted
        // by a lax wildcard (whose own global declaration governs)
        return this.schema.elements.Get(name);
    }

    /// <summary>
    /// Whether an element selected by an identity constraint was strictly
    /// assessed. Walking up from the element, it is not if the element or an
    /// ancestor was recorded as not assessed, or if some element on the path is
    /// not declared in its parent's content model but matches one of the
    /// parent's skip wildcards (checked before the global declaration fallback,
    /// like the child validation). A parent without a complex type does not stop
    /// the walk. A node that is not an element passes.
    /// </summary>
    internal bool IsICNodeVisible(IXdmNode node)
    {
        for (IXdmNode? cur = node; cur != null && cur.IsElement; cur = cur.Parent)
        {
            if (this.unassessed.Contains(cur))
                return false;
            IXdmNode? par = cur.Parent;
            if (par == null || !par.IsElement)
                break;
            if (!(ElementTypeOf(par) is XsdComplexType pt))
                continue;
            XsdName name = XsdInstanceValidator.NameOf(cur);
            ChildModel model = ChildModelOf(pt);
            if (model.decls.ContainsKey(name))
                continue;
            // Mirror validateChildren's attribution order: a skip wildcard absorbs
            // the child before the global-declaration fallback is consulted
            foreach (var wc in model.skipWc)
                if (wc.Matches(name))
                    return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>icFilter</code>: drop identity-constraint-selected nodes
    /// that sit inside a skip-absorbed subtree (1.1 section 3.11.4: only
    /// strictly-assessed nodes reach the target and qualified node sets).
    /// </summary>
    internal List<IXdmNode> IcFilter(List<IXdmNode> nodes)
    {
        if (!IsXsd11)
            return nodes;
        List<IXdmNode> ret = new();
        foreach (var node in nodes)
            if (IsICNodeVisible(node))
                ret.Add(node);
        return ret;
    }
}
