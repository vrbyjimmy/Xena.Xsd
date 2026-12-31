// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd;

/// <summary>
/// The XSLT/XPath schema-awareness bridge (go-xslt <code>bridge.go</code>):
/// component lookup by name, derivation tests, casting to schema types and
/// validation of an existing tree in place, exposed as the
/// <code>IXdmSchemaSet</code> SPI of <code>phoxtrot-xdm</code>.
/// 
/// The walk runs on a detached, text-normalised clone of the subtree (a
/// constructed tree has empty and adjacent text nodes, which the validator
/// never sees from the parser, and its ancestors must not be reachable from
/// identity constraints), and the annotations are written back to the caller's
/// nodes only after the validation succeeded. The state of one validation is an
/// XsdValidationRun; the schema is never changed.
/// </summary>
sealed class XsdBridge : IXdmSchemaSet
{
    private static readonly XdmQName AnyType = new XdmQName(XdmConstants.NsXs, "anyType", "xs");
    /// <summary>The local name of an anonymous type starts with this; no NCName can.</summary>
    private const string AnonymousPrefix = "#t";

    /// <summary>The cloned subtree of a validation and, in document order, its elements and attributes with the originals.</summary>
    private sealed record Cloned(IXdmNode Root, List<IXdmNode> Clones, List<IXdmNode> Originals)
    {}

    /// <summary>
    /// The annotation of a node: its type and the type its value was validated
    /// against. Also the key of the schema types cached by
    /// XsdValidationRun.getAssertSchemaType.
    /// </summary>
    internal sealed record TypeKey(IXsdType Type, IXsdType ValueType)
    {
        /// <summary>
        /// Two keys are equal if they hold the very same type objects: types are
        /// compared by identity, as two anonymous types may look alike but are
        /// different components.
        /// </summary>
        public bool Equals(TypeKey? other)
        {
            return other is not null && ReferenceEquals(other.Type, Type) && ReferenceEquals(other.ValueType, ValueType);
        }

        /// <summary>Consistent with the identity-based .equals(Object).</summary>
        public override int GetHashCode()
        {
            return RuntimeHelpers.GetHashCode(Type) * 31 + RuntimeHelpers.GetHashCode(ValueType);
        }
    }

    private readonly XsdSchema schema;
    /// <summary>go-xslt <code>NodeValidateOptions.LenientEntities</code>, see XsdSchemaProvider.</summary>
    private readonly bool lenientEntities;
    private readonly ReadWriteLock rWLock = new ReadWriteLock();
    /// <summary>The anonymous-type registry (go-xslt <code>anonReg</code>), both directions.</summary>
    private Dictionary<IXsdType, XdmQName> anonymousNames = new();
    private Dictionary<string, IXsdType> anonymousTypes = new();

    /// <summary>
    /// Create a bridge that is lenient about xs:ENTITY values, as an XSLT host
    /// needs it (see XsdSchemaProvider.createSchemaSet(XsdSchema)).
    /// </summary>
    internal XsdBridge(XsdSchema schema)
        : this(schema, true)
    {
    }

    internal XsdBridge(XsdSchema schema, bool lenientEntities)
    {
        this.schema = schema;
        this.lenientEntities = lenientEntities;
    }

    internal XsdSchema Schema => this.schema;

    /// <summary>
    /// go-xslt <code>anonName</code>: an anonymous type gets a stable identity,
    /// assigned in the order it is asked for. Per component and per schema set;
    /// the name cannot be spelled in a schema document or a stylesheet.
    /// </summary>
    internal XdmQName GetAnonymousName(IXsdType type)
    {
        XdmQName? existing = this.rWLock.ReadLockedGet(() => this.anonymousNames.GetValueOrDefault(type));
        if (existing != null)
            return existing;
        return this.rWLock.WriteLockedGet(() => {
            XdmQName? name = this.anonymousNames.GetValueOrDefault(type);
            if (name == null)
            {
                name = new XdmQName("", AnonymousPrefix + (this.anonymousNames.Count + 1));
                this.anonymousNames[type] = name;
                this.anonymousTypes[name.LocalName] = type;
            }
            return name;
        });
    }

    /// <summary>
    /// The reverse of .getAnonymousName(IXsdType): resolve a name handed
    /// out for an anonymous type. Only a name in no namespace whose local part
    /// starts with .ANONYMOUS_PREFIX is looked up.
    /// </summary>
    private IXsdType? GetAnonymousType(XsdName name)
    {
        if (name.Space.Length != 0 || !name.Local.StartsWith(AnonymousPrefix, StringComparison.Ordinal))
            return null;
        return this.rWLock.ReadLockedGet(() => this.anonymousTypes.GetValueOrDefault(name.Local));
    }

    /// <summary>
    /// go-xslt <code>typeByName</code>: resolve a type name over the schema's
    /// global types and the built-ins, with the rules of an instance's
    /// <code>xsi:type</code> - the XDM-only names are not schema types, and the
    /// built-ins of XSD 1.1 do not exist under 1.0.
    /// </summary>
    internal IXsdType? TypeByName(XsdName name)
    {
        if (XsdConstants.NsXs.Equals(name.Space))
        {
            string local = name.Local;
            if ("untyped".Equals(local) ||
                "untypedAtomic".Equals(local) ||
                "numeric".Equals(local) ||
                (!this.schema.IsXsd11 && ("anyAtomicType".Equals(local) || XsdCompiler.IsXsd11OnlyBuiltin(local))))
                return null;
            if ("error".Equals(local))
                return XsdSimpleType.Error;
            XsdSimpleType? list = XsdCompiler.BuiltinList(local);
            if (list != null)
                return list;
            AtomicType? atom = XsdCompiler.BuiltinAtom(local);
            if (atom != null)
            {
                XsdSimpleType simple = XsdSimpleType.Builtin(atom.Value);
                if (atom == AtomicType.DateTimeStamp)
                {
                    simple.facets.explicitTZ = "required";
                    simple.facets.@fixed.Add("explicitTimezone");
                }
                return simple;
            }
            if ("anyType".Equals(local))
                return XsdComplexType.AnyType();
            return this.schema.types.Get(name);
        }
        IXsdType? anonymous = GetAnonymousType(name);
        return anonymous != null ? anonymous : this.schema.types.Get(name);
    }

    /// <summary>
    /// Wrap a schema type as the <code>IXdmTypeDefinition</code> of the SPI, under
    /// its global name, or for an anonymous type without one. A new wrapper is
    /// created on every call; two wrappers are equal for the same type object or
    /// the same global name.
    /// </summary>
    internal XsdTypeDefinition DefinitionOf(IXsdType type)
    {
        return new XsdTypeDefinition(this, type, XsdTypeDefinition.NameOf(type));
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The name is resolved with .typeByName(XsdName), so the names
    /// handed out for anonymous types resolve as well.
    /// </summary>
    public IXdmTypeDefinition? GetTypeDefinition(XdmQName name)
    {
        IXsdType? type = TypeByName(XsdName.Of(name));
        return type == null ? null : DefinitionOf(type);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// A new view is created on every call.
    /// </summary>
    public IXdmElementDeclaration? GetElementDeclaration(XdmQName name)
    {
        XsdElementDecl? decl = this.schema.elements.Get(XsdName.Of(name));
        return decl == null ? null : new XsdElementDeclaration(this, decl);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// A new view is created on every call.
    /// </summary>
    public IXdmAttributeDeclaration? GetAttributeDeclaration(XdmQName name)
    {
        XsdAttributeDecl? decl = this.schema.attributes.Get(XsdName.Of(name));
        return decl == null ? null : new XsdAttributeDeclaration(this, decl);
    }

    /// <summary>
    /// go-xslt <code>cloneForValidation</code>: deep-copy an element into a
    /// detached tree with merged adjacent text nodes and no empty ones, and
    /// record every element and attribute with its original. Comments and
    /// processing instructions are left out; they have no part in validity.
    /// Iterative.
    /// </summary>
    private static Cloned CloneForValidation(IXdmNode element)
    {
        List<IXdmNode> clones = new();
        List<IXdmNode> originals = new();
        IXdmNode root = IXdmNode.CreateElement(element.Name!, element.Line, element.Column);
        Stack<IXdmNode[]> work = new();
        work.Push(new IXdmNode[] { element, root });
        while (work.Count != 0)
        {
            IXdmNode[] pair = work.Pop();
            IXdmNode orig = pair[0];
            IXdmNode copy = pair[1];
            clones.Add(copy);
            originals.Add(orig);
            foreach (var entry in orig.DeclaredNamespaces)
                copy.DeclareNamespace(entry.Key, entry.Value);
            foreach (var attr in orig.GetAllAttributes())
            {
                // The copy reports the location of its copied element
                IXdmNode attrCopy = IXdmNode.CreateAttribute(attr.Name!, attr.Value!);
                copy.AddAttribute(attrCopy);
                clones.Add(attrCopy);
                originals.Add(attr);
            }
            List<IXdmNode[]> children = new();
            StringBuilder? text = null;
            int childrenCount = orig.ChildCount;
            for (int i = 0; i <= childrenCount; i++)
            {
                IXdmNode? child = i < childrenCount ? orig.GetChildAtIndex(i) : null;
                if (child != null && child.IsText)
                {
                    if (text == null)
                        text = new StringBuilder();
                    text.Append(child.Value);
                    continue;
                }
                if (text != null && text.Length > 0)
                {
                    copy.AppendChild(IXdmNode.CreateText(text.ToString()));
                    text = null;
                }
                if (child != null && child.IsElement)
                {
                    IXdmNode childCopy = IXdmNode.CreateElement(child.Name!, child.Line, child.Column);
                    copy.AppendChild(childCopy);
                    children.Add(new IXdmNode[] { child, childCopy });
                }
            }
            for (int i = children.Count - 1; i >= 0; i--)
                work.Push(children[i]);
        }
        // Detaching loses the bindings declared on an ancestor, which xsi:type and
        // QName values resolve against
        IReadOnlyDictionary<string, string> declared = element.DeclaredNamespaces;
        foreach (var entry in element.GetInScopeNamespaces() )
            if (!"xml".Equals(entry.Key) && !declared.ContainsKey(entry.Key))
                root.DeclareNamespace(entry.Key, entry.Value);
        root.AssignDocumentOrder();
        return new Cloned(root, clones, originals);
    }

    private static bool IsXmlWhitespace(string text)
    {
        // Unlike XmlWhitespace.isAllXmlWhitespace, the empty string counts as whitespace only
        return text.Length == 0 || XsdLexical.IsAllXmlWhitespace(text);
    }

    private static bool IsSingleToken(string value)
    {
        return XsdLexHelper.XmlFields(value).Count == 1;
    }

    /// <summary>
    /// XDM 3.1 sections 6.2.3 and 6.3.3: <code>is-id</code> if the typed value is
    /// a single xs:ID (also as the only item of a list), <code>is-idrefs</code>
    /// if an item of the typed value is an xs:IDREF.
    /// </summary>
    private static XdmIdKind GetSchemaIDKind(XdmSchemaType type, string value)
    {
        XdmQName? @base = type.AtomicBase;
        if (@base == null)
            return XdmIdKind.None;
        switch (@base.LocalName)
        {
            case "ID":
                return !type.IsList || IsSingleToken(value) ? XdmIdKind.Id : XdmIdKind.None;
            case "IDREF":
                return type.IsList ? XdmIdKind.IdRefs : XdmIdKind.IdRef;
            default:
                return XdmIdKind.None;
        }
    }

    /// <summary>
    /// The type a node's value was validated against: for a union, the member
    /// that accepted the value (go-xslt <code>acceptingUnionMember</code>); the
    /// node's own type otherwise.
    /// </summary>
    private static IXsdType ValueTypeOf(IXsdType type, string value, IXdmNode at, XsdVersion version)
    {
        if (type is XsdSimpleType simple && simple != XsdSimpleType.Absent && simple.variety == XsdVariety.Union)
        {
            XsdSimpleType? member = XsdTypeDefinition.AcceptingMember(simple, value, at, version);
            if (member != null)
                return member;
        }
        return type;
    }

    /// <summary>
    /// The <code>XdmSchemaType</code> annotation for a node's type and the type
    /// its value was validated against, shared through <code>aCache</code> so
    /// that all nodes with the same pair of types get the same annotation object
    /// within one write-back.
    /// </summary>
    private XdmSchemaType SchemaTypeOf(Dictionary<TypeKey, XdmSchemaType> cache, IXsdType type, IXsdType valueType)
    {
        return cache.ComputeIfAbsent(new TypeKey(type, valueType), k => XdmSchemaType.Of(DefinitionOf(k.Type), DefinitionOf(k.ValueType)));
    }

    /// <summary>
    /// A default attribute in a namespace needs a prefix bound to it on the
    /// element: an existing one, or a new declaration (namespace fixup as in XSD
    /// 1.1 section 3.4.5.1).
    /// </summary>
    private static XdmQName FixupAttributeName(IXdmNode element, XsdName name)
    {
        if (name.Space.Length == 0)
            return new XdmQName(name.Local);
        if (XdmConstants.NsXml.Equals(name.Space))
            return new XdmQName(name.Space, name.Local, "xml");
        OrderedDictionary<string, string> inScope = element.GetInScopeNamespaces();
        foreach (var entry in inScope)
            if (entry.Key.Length != 0 && name.Space.Equals(entry.Value))
                return new XdmQName(name.Space, name.Local, entry.Key);
        int n = 1;
        while (inScope.ContainsKey("ns" + n))
            n++;
        string prefix = "ns" + n;
        element.DeclareNamespace(prefix, name.Space);
        return new XdmQName(name.Space, name.Local, prefix);
    }

    /// <summary>
    /// Write the types the validation recorded onto the caller's nodes
    /// (go-xslt <code>annotate</code>). A node that was not assessed (absorbed by
    /// a skip wildcard) has its annotation replaced by xs:anyType, because a
    /// stale one would be worse than none.
    /// </summary>
    private void Annotate(Cloned cloned, XsdValidationRun run)
    {
        Dictionary<IXdmNode, IXsdType>? types = run.NodeTypes;
        Dictionary<TypeKey, XdmSchemaType> cache = new();
        for (int i = 0; i < cloned.Clones.Count; i++)
        {
            IXdmNode copy = cloned.Clones [i];
            IXdmNode orig = cloned.Originals [i];
            bool element = orig.IsElement;
            IXsdType? type = types!.GetValueOrDefault(copy);
            if (type == null)
            {
                orig.SchemaType = null;
                orig.IsNilled = false;
                orig.TypeAnnotation = element ? AnyType : null;
                continue;
            }
            bool nilled = element && run.NodeNilled!.Contains(copy);
            IXsdType valueType = nilled ? type : ValueTypeOf(type, copy.StringValue, copy, run.Schema.Version);
            XdmSchemaType schemaType = SchemaTypeOf(cache, type, valueType);
            orig.SchemaType = schemaType;
            orig.TypeAnnotation = null;
            if (element)
            {
                // [nilled] is assigned unconditionally: this episode replaces what a
                // previous one left
                orig.IsNilled = nilled;
                if (schemaType.AtomicBase != null && !nilled)
                    orig.IdKind = GetSchemaIDKind(schemaType, orig.StringValue);
            }
            else
            {
                XdmIdKind kind = GetSchemaIDKind(schemaType, orig.Value!);
                if (kind != XdmIdKind.None)
                {
                    orig.IdKind = kind;
                    orig.SetValue(XdmTreeBuilder.NormaliseTokenised(orig.Value!));
                }
            }
        }
    }

    /// <summary>
    /// go-xslt <code>supplyDefaults</code>: materialise the default and fixed
    /// attributes the validation supplied on the caller's elements.
    /// </summary>
    private bool SupplyDefaults(Cloned cloned, XsdValidationRun run)
    {
        Dictionary<IXdmNode, List<DefaultAttr>>? defaults = run.NodeDefaults;
        if (defaults!.Count == 0)
            return false;
        Dictionary<TypeKey, XdmSchemaType> cache = new();
        bool changed = false;
        for (int i = 0; i < cloned.Clones.Count; i++)
        {
            IXdmNode copy = cloned.Clones [i];
            IXdmNode orig = cloned.Originals [i];
            if (!orig.IsElement)
                continue;
            List<DefaultAttr>? list = defaults.GetValueOrDefault(copy);
            if (list == null)
                continue;
            foreach (DefaultAttr @default in list)
            {
                // Only an absent use is recorded, but the same original can be reached
                // by more than one episode
                if (orig.GetAttribute(@default.Name.Space, @default.Name.Local) != null)
                    continue;
                // The default attribute reports the location of its element
                IXdmNode attr = IXdmNode.CreateAttribute(FixupAttributeName(orig, @default.Name), @default.Value);
                orig.AddAttribute(attr);
                changed = true;
                if (@default.Type != null)
                {
                    IXsdType valueType = ValueTypeOf(@default.Type, @default.Value, orig, run.Schema.Version);
                    XdmSchemaType schemaType = SchemaTypeOf(cache, @default.Type, valueType);
                    attr.SchemaType = schemaType;
                    XdmIdKind kind = GetSchemaIDKind(schemaType, @default.Value);
                    if (kind != XdmIdKind.None)
                    {
                        attr.IdKind = kind;
                        attr.SetValue(XdmTreeBuilder.NormaliseTokenised(@default.Value));
                    }
                }
            }
        }
        return changed;
    }

    /// <summary>
    /// Materialise the content a default or fixed value constraint supplied to
    /// an element without character or element children (cvc-elt.5.1): XDM 3.1
    /// section 6.2.4 gives an element of a simple type or with simple content a
    /// text node holding its [schema normalized value], none if that is empty.
    /// The value is whitespace-normalised by the type (for a union, by the
    /// accepting member) and appended to the element and to its validation
    /// copy, so that the annotation sees it.
    /// </summary>
    private static bool SupplyDefaultContent(Cloned cloned, XsdValidationRun run)
    {
        Dictionary<IXdmNode, DefaultContent>? content = run.NodeDefaultContent;
        if (content == null || content.Count == 0)
            return false;
        bool changed = false;
        for (int i = 0; i < cloned.Clones.Count; i++)
        {
            IXdmNode copy = cloned.Clones [i];
            DefaultContent? @default = content.GetValueOrDefault(copy);
            if (@default == null)
                continue;
            IXdmNode orig = cloned.Originals [i];
            IXsdType valueType = ValueTypeOf(@default.Type, @default.Value, copy, run.Schema.Version);
            XsdSimpleType wSType = valueType is XsdSimpleType st ? st : @default.Type;
            string normalised = XsdWhiteSpace.Apply(wSType.EffectiveWhiteSpace(), @default.Value);
            if (normalised.Length == 0)
                continue;
            // The text node reports the location of its element
            orig.AppendChild(IXdmNode.CreateText(normalised));
            copy.AppendChild(IXdmNode.CreateText(normalised));
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// go-xslt <code>stripElementOnlyWhitespace</code>: a whitespace-only text
    /// node cannot survive in an element whose type has element-only content
    /// (XDM 3.1 section 6.7.3).
    /// </summary>
    private static bool StripElementOnlyWhitespace(Cloned cloned, XsdValidationRun run)
    {
        bool changed = false;
        Dictionary<IXdmNode, IXsdType>? types = run.NodeTypes;
        for (int i = 0; i < cloned.Clones.Count; i++)
        {
            IXdmNode orig = cloned.Originals [i];
            if (!orig.IsElement || orig.ChildCount == 0)
                continue;
            if (!(types!.GetValueOrDefault(cloned.Clones [i]) is XsdComplexType ct) ||
                ct.kind != XsdContentKind.ElementOnly)
                continue;
            foreach (var child in orig.GetAllChildren())
                if (child.IsText && IsXmlWhitespace(child.Value!))
                {
                    orig.RemoveChild(child);
                    changed = true;
                }
        }
        return changed;
    }

    /// <summary>go-xslt <code>ValidateNode</code>: validate an element in place.</summary>
    private bool ValidateInPlace(IXdmNode element, IXsdType? type, bool document)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Schema location hints are never followed: the component set of an XSLT
        // host is fixed by xsl:import-schema. Their position still matters (XSD
        // 1.0 section 4.3.2).
        XsdError? lateHint = XsdInstanceValidator.CheckLateHints(this.schema, element);
        if (lateHint != null)
            throw new XdmValidationException(lateHint.ToString(), new XsdInvalidException(lateHint));
        Cloned cloned = CloneForValidation(element);
        XsdValidationRun run = new XsdValidationRun(this.schema, element.OwnerDocument);
        run.SetElementScope(!document);
        run.SetLenientEntities(this.lenientEntities);
        run.EnableNodeTypes();
        run.EnableNodeNilled();
        run.EnableNodeDefaults();
        try
        {
            if (type == null)
                XsdInstanceValidator.ValidateRoot(run, cloned.Root);
            else
                XsdInstanceValidator.ValidateRoot(run, cloned.Root, (r, e) => XsdInstanceValidator.ValidateAsType(r, type, e));
            if (document)
                run.CheckIDRefs();
        }
        catch (XsdInvalidException ex)
        {
            throw new XdmValidationException(ex.Error.ToString(), ex, ex.Error.Code.StartsWith("cvc-id.", StringComparison.Ordinal));
        }
        catch (XsdUnsupportedException ex)
        {
            // No verdict (e.g. elements nested beyond the depth bound): the SPI
            // knows only valid or not
            throw new XdmValidationException("cannot be validated: " + ex.Message, ex);
        }
        bool content = SupplyDefaultContent(cloned, run);
        Annotate(cloned, run);
        bool added = SupplyDefaults(cloned, run);
        bool stripped = StripElementOnlyWhitespace(cloned, run);
        return content || added || stripped;
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The validation runs on a detached clone (see
    /// boolean)). When it added
    /// default attributes or default element content, or removed whitespace text
    /// nodes, the document order is assigned again from the element. The message of an error is prefixed
    /// with the element's EQName.
    /// </summary>
    public void ValidateElement(IXdmNode element, IXdmTypeDefinition? type, bool documentLevel)
    {
        IXsdType? xsdType = null;
        if (type != null)
        {
            if (!(type is XsdTypeDefinition def))
                throw new ArgumentException("Not a type definition of this schema processor: " + type);
            xsdType = def.Type;
        }
        try
        {
            if (ValidateInPlace(element, xsdType, documentLevel))
                element.AssignDocumentOrder();
        }
        catch (XdmValidationException ex)
        {
            throw new XdmValidationException("Element " + element.Name!.EQName + " is not valid: " + ex.Message, ex, ex.IsDocumentConstraint);
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The document element is validated with
    /// boolean) against its global
    /// declaration, with the document-level constraints. When the structure
    /// changed, the document order of the whole document is assigned again.
    /// Default and fixed attributes are materialised, and so is the default or
    /// fixed content of an element without character or element children that
    /// has a simple type or simple content (a text node with the schema
    /// normalized value, XDM 3.1 section 6.2.4).
    /// </summary>
    public void ValidateDocument(IXdmNode document)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!document.IsDocument)
            throw new ArgumentException("Not a document node");
        IXdmNode? root = XsdNodes.RootElement(document);
        if (root == null)
            throw new ArgumentException("The document has no document element");
        try
        {
            if (ValidateInPlace(root, null, true))
                document.AssignDocumentOrder();
        }
        catch (XdmValidationException ex)
        {
            throw new XdmValidationException("Document is not valid: " + ex.Message, ex, ex.IsDocumentConstraint);
        }
    }
}
