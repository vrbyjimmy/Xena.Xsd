// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd;

/// <summary>
/// IXdmTypeDefinition over a compiled IXsdType. A reference to a
/// built-in type is a fresh, nameless sentinel in the compiled model, so the
/// name is carried here (go-xslt <code>builtinRefName</code>). Two definitions
/// are equal if they describe the same component: the same instance, or the
/// same type name.
/// </summary>
sealed class XsdTypeDefinition : IXdmTypeDefinition
{
    /// <summary>How far a base chain, a union or a list is followed.</summary>
    private const int MaxDepth = 64;

    private readonly XsdBridge bridge;
    private readonly IXsdType type;
    /// <summary>The name of the type, XsdName.NONE for an anonymous one.</summary>
    private readonly XsdName name;

    internal XsdTypeDefinition(XsdBridge bridge, IXsdType type, XsdName name)
    {
        this.bridge = bridge;
        this.type = type;
        this.name = name;
    }

    /// <summary>
    /// go-xslt <code>builtinRefName</code>: the name of a pristine reference to a
    /// built-in atomic type, which the compiled model materialises as a nameless
    /// sentinel. Not named: an anonymous restriction of a built-in (facets of its
    /// own), and the ur-type sentinel, which is xs:anySimpleType here.
    /// </summary>
    private static XsdName BuiltinRefName(XsdSimpleType type)
    {
        if (type.variety != XsdVariety.Atomic ||
            !type.baseBuiltin ||
            type.@base != null ||
            type.assertions.Count != 0)
            return XsdName.None;
        AtomicType prim = type.ResolvePrim();
        if (prim == AtomicType.AnyAtomicType)
            return type.facets.Any() ? XsdName.None : new XsdName(XsdConstants.NsXs, "anySimpleType");
        if (type.facets.Any() && prim != AtomicType.DateTimeStamp)
            return XsdName.None;
        return new XsdName(XsdConstants.NsXs, prim.LocalName);
    }


    internal static XsdName NameOf(IXsdType type)
    {
        if (type is XsdComplexType ct)
            return ct.name;
        XsdSimpleType st = (XsdSimpleType)type;
        if (st == XsdSimpleType.Absent)
            return XsdName.None;
        return st.name.IsZero ? BuiltinRefName(st) : st.name;
    }

    internal IXsdType Type => this.type;

    public XdmQName? Name => this.name.IsZero ? null : new XdmQName(this.name.Space, this.name.Local);

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// An anonymous type gets the name the bridge assigns to it (see
    /// XsdBridge.getAnonymousName(IXsdType)), stable per type and schema
    /// set.
    /// </summary>
    public XdmQName AnnotationName => this.name.IsZero ? bridge.GetAnonymousName(this.type) : new XdmQName(this.name.Space, this.name.Local);

    public bool IsComplex => this.type is XsdComplexType;

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The content kind of a complex type is mapped one to one, except that an
    /// element-only kind whose model is written empty (no particle, an xs:sequence
    /// without children, see XsdComponentChecks.isEmptyContentType) and that
    /// has no open content is the empty content type (XSD 1.1 Part 1 section
    /// 3.4.2.3.3), whose typed value is the empty sequence (XDM 3.1 section 6.2.2).
    /// </summary>
    public XdmContentType ContentType
    {
        get
        {
            if (this.type is XsdComplexType ct)
                return (ct.kind) switch
                {
                    XsdContentKind.Empty => XdmContentType.Empty,
                        XsdContentKind.Simple => XdmContentType.Simple,
                        XsdContentKind.ElementOnly => this.bridge.Schema.EffectiveOpenContent(ct) == null &&
                        XsdComponentChecks.IsEmptyContentType(ct) ? XdmContentType.Empty
                        : XdmContentType.ElementOnly,
                        XsdContentKind.Mixed => XdmContentType.Mixed,
                        _ => throw new InvalidOperationException(ct.kind.ToString()),
                };
            return XdmContentType.Simple;
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The content simple type of a complex type is wrapped anew on every call.
    /// </summary>
    public IXdmTypeDefinition? SimpleContentType
    {
        get
        {
            if (this.type is XsdSimpleType)
                return this;
            XsdComplexType ct = (XsdComplexType)this.type;
            if (ct.kind != XsdContentKind.Simple || ct.simpleType == null)
                return null;
            return this.bridge.DefinitionOf(ct.simpleType);
        }
    }


    private XsdSimpleType? GetSimple()
    {
        return XsdComponentParser.SimpleContentType(this.type);
    }

    private bool IsAnySimpleType()
    {
        return this.type is XsdSimpleType st && st != XsdSimpleType.Absent && XsdSimpleType.IsURTypeOf(st);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The absent type (an unresolved type reference) has no variety either.
    /// </summary>
    public XdmSimpleVariety? Variety
    {
        get
        {
            if (!(this.type is XsdSimpleType st) || st == XsdSimpleType.Absent || IsAnySimpleType())
                return null;
            return (st.variety) switch
            {
                XsdVariety.Atomic => XdmSimpleVariety.Atomic,
                    XsdVariety.List => XdmSimpleVariety.List,
                    XsdVariety.Union => XdmSimpleVariety.Union,
                    _ => throw new InvalidOperationException(st.variety.ToString()),
            };
        }
    }

    /// <summary>
    /// go-xslt <code>listItemSimpleType</code>: the item type of a list, which a
    /// restriction of the list keeps on its base.
    /// </summary>
    internal static XsdSimpleType? ListItemOf(XsdSimpleType type)
    {
        XsdSimpleType? cur = type;
        for (int i = 0; cur != null && i < MaxDepth; i++)
        {
            if (cur.item != null)
                return cur.item;
            cur = cur.@base;
        }
        return null;
    }


    internal static List<XsdSimpleType> MembersOf(XsdSimpleType type)
    {
        XsdSimpleType? cur = type;
        for (int i = 0; cur != null && i < MaxDepth; i++)
        {
            if (cur.members.Count != 0)
                return cur.members;
            cur = cur.@base;
        }
        return new();
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// For a restriction of a list the item type is taken from the nearest
    /// type on the base chain that declares one (see
    /// .listItemOf(XsdSimpleType)).
    /// </summary>
    public IXdmTypeDefinition? ItemType
    {
        get
        {
            if (this.type is XsdSimpleType st && st.variety == XsdVariety.List)
            {
                XsdSimpleType? item = ListItemOf(st);
                if (item != null)
                    return this.bridge.DefinitionOf(item);
            }
            return null;
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The direct members are returned in declaration order (a member that is
    /// itself a union is not expanded); for a restriction of a union they come
    /// from the nearest type on the base chain that has members.
    /// </summary>
    public List<IXdmTypeDefinition> MemberTypes
    {
        get
        {
            List<IXdmTypeDefinition> ret = new();
            if (this.type is XsdSimpleType st && st.variety == XsdVariety.Union)
                foreach (var member in MembersOf(st))
                    ret.Add(this.bridge.DefinitionOf(member));
            return ret;
        }
    }

    public bool HasUnionFacets => this.type is XsdSimpleType st && st.HasUnionFacets;

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The type is the one the primitive resolution of the compiled type gives,
    /// with the prefix <code>xs</code>. An atomic type that resolves to
    /// xs:anyAtomicType, the absent type and every non-atomic type give
    /// <code>null</code>.
    /// </summary>
    public XdmQName? BuiltinAtomicType
    {
        get
        {
            if (!(this.type is XsdSimpleType st) ||
                st == XsdSimpleType.Absent ||
                st.variety != XsdVariety.Atomic)
                return null;
            AtomicType prim = st.ResolvePrim();
            if (prim == AtomicType.AnyAtomicType)
                return null;
            return new XdmQName(XdmConstants.NsXs, prim.LocalName, "xs");
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// A complex type without an explicit base derives from xs:anyType. For
    /// simple types: xs:anySimpleType derives from xs:anyType; a type with a
    /// base link (a restriction of a user-defined type) has that base; a list
    /// or union without one has xs:anySimpleType; a named restriction of a
    /// built-in has that built-in; and a built-in has its parent in the built-in
    /// hierarchy, or xs:anySimpleType below xs:anyAtomicType. The absent type
    /// has no base.
    /// </summary>
    public IXdmTypeDefinition? BaseType
    {
        get
        {
            if (this.type is XsdComplexType ct)
            {
                if (ct.IsAnyType)
                    return null;
                return this.bridge.DefinitionOf(ct.baseType != null ? ct.baseType : XsdComplexType.AnyType());
            }
            XsdSimpleType st = (XsdSimpleType)this.type;
            if (st == XsdSimpleType.Absent)
                return null;
            if (IsAnySimpleType())
                return this.bridge.DefinitionOf(XsdComplexType.AnyType());
            if (st.@base != null)
                return this.bridge.DefinitionOf(st.@base);
            if (st.variety != XsdVariety.Atomic)
                return this.bridge.DefinitionOf(XsdSimpleType.AnySimpleType());
            if (!st.name.IsZero)
            {
                // A user-defined restriction of a built-in
                return this.bridge.DefinitionOf(XsdSimpleType.Builtin(st.ResolvePrim()));
            }
            AtomicType? parent = st.ResolvePrim().Parent;
            return this.bridge.DefinitionOf(parent == null || parent == AtomicType.AnyAtomicType ? XsdSimpleType.AnySimpleType()
                                                                                                                                                                                                : XsdSimpleType.Builtin(parent.Value));
        }
    }

    /// <summary>
    /// Is this type the base, or derived from it by restriction or extension?
    /// go-xslt <code>derivesFromMode</code> without union substitution, with the
    /// two corrections the SPI needs: a complex type does not derive from
    /// xs:anySimpleType unless its content is simple, and the simple content of a
    /// complex type takes part in the built-in hierarchy.
    /// </summary>
    private bool DerivesFrom(IXsdType @base)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (@base is XsdSimpleType sBase && this.type is XsdComplexType ct)
        {
            if (ct.kind != XsdContentKind.Simple || ct.simpleType == null)
                return false;
            return XsdDerivation.DerivesFromMode(ct, sBase, false) ||
                XsdDerivation.SimpleDerivesFromMode(ct.simpleType, sBase, false);
        }
        return XsdDerivation.DerivesFromMode(this.type, @base, false);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// A definition of another schema processor is never a base. Two types are
    /// the same if they are the same object or share a global name, so that
    /// types of different schema sets describing the same component compare
    /// equal; otherwise derivation is decided by ._derivesFrom.
    /// </summary>
    public bool IsDerivedFrom(IXdmTypeDefinition @base)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!(@base is XsdTypeDefinition other))
            return false;
        if (other.type == this.type)
            return true;
        // By name for named types, so that types of different schema sets that
        // describe the same component compare equal
        if (!this.name.IsZero && this.name.Equals(other.name))
            return true;
        return DerivesFrom(other.type);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The name is first compared with this type's own name, then resolved with
    /// XsdBridge.typeByName(XsdName) (built-ins included, subject to the
    /// version rules of <code>xsi:type</code>); an unknown name gives
    /// <code>false</code>.
    /// </summary>
    public bool IsDerivedFrom(XdmQName @base)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdName name = XsdName.Of(@base);
        if (!this.name.IsZero && this.name.Equals(name))
            return true;
        IXsdType? type = this.bridge.TypeByName(name);
        return type != null && DerivesFrom(type);
    }

    /// <summary>
    /// Recursive worker of .isNamespaceSensitive(): an atomic type whose
    /// primitive is xs:QName or xs:NOTATION is sensitive, a list if its item type
    /// is, a union if any member is.
    /// </summary>
    private static bool IsNamespaceSensitiveImpl(XsdSimpleType? type, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null || depth > MaxDepth || type == XsdSimpleType.Absent)
            return false;
        switch (type.variety)
        {
            case XsdVariety.Atomic:
            {
                AtomicType prim = type.ResolvePrim();
                return prim == AtomicType.QName || prim == AtomicType.Notation;
            }
            case XsdVariety.List:
                return IsNamespaceSensitiveImpl(ListItemOf(type), depth + 1);
            default:
                foreach (var member in MembersOf(type))
                    if (IsNamespaceSensitiveImpl(member, depth + 1))
                        return true;
                return false;
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// For a complex type the content simple type decides; a complex type
    /// without simple content is not namespace sensitive.
    /// </summary>
    public bool IsNamespaceSensitive => IsNamespaceSensitiveImpl(GetSimple(), 0);

    /// <summary>
    /// The context for the prefixes of a value: a detached element declaring the
    /// prefixes the value uses, as the resolver binds them.
    /// </summary>
    private static IXdmNode? NamespaceContext(string lexical, Func<string, string>? namespaceResolver)
    {
        if (namespaceResolver == null)
            return null;
        IXdmNode ret = IXdmNode.CreateElement(new XdmQName("x"));
        string @default = namespaceResolver("");
        if (@default != null && @default.Length != 0)
            ret.DeclareNamespace("", @default);
        foreach (var token in XsdLexHelper.XmlFields(lexical))
        {
            int colon = token.IndexOf(':');
            if (colon <= 0)
                continue;
            string prefix = token[0..colon];
            string uri = namespaceResolver(prefix);
            if (uri != null && uri.Length != 0)
                ret.DeclareNamespace(prefix, uri);
        }
        return ret;
    }

    /// <summary>
    /// The first member of a union that accepts the value, followed to an atomic
    /// or list member, through at most .MAX_DEPTH nested unions.
    /// </summary>
    internal static XsdSimpleType? AcceptingMember(XsdSimpleType union, string raw, IXdmNode? at, XsdVersion version)
    {
        XsdSimpleType cur = union;
        for (int i = 0; i < MaxDepth; i++)
        {
            XsdSimpleType? found = null;
            foreach (var member in MembersOf(cur))
            {
                // Fast path: a member whose primitive refuses the lexical is skipped
                // without an exception
                if (XsdSimpleTypeValidator.IsLexicallyRefused(member, raw, version))
                    continue;
                try
                {
                    XsdSimpleTypeValidator.ValidateIn(member, raw, at, version);
                    found = member;
                    break;
                }
                catch (XsdInvalidException)
                {
                    // Next member
                }
            }
            if (found == null)
                return null;
            if (found.variety != XsdVariety.Union)
                return found;
            cur = found;
        }
        return null;
    }


    private XdmQName BuiltinOf(XsdSimpleType atomic)
    {
        AtomicType prim = atomic.ResolvePrim();
        return new XdmQName(XdmConstants.NsXs, prim == AtomicType.AnyAtomicType ? "untypedAtomic" : prim.LocalName, "xs");
    }

    /// <summary>
    /// Split a valid value into the typed tokens of .validate: a list
    /// contributes one token per whitespace-separated item, typed by the item
    /// type (none without an item type); a union contributes the tokens of the
    /// first member that accepts the value (the value is valid, so one does);
    /// an atomic type contributes one token with the value after its whiteSpace
    /// processing, typed by the built-in of its primitive.
    /// </summary>
    private void CollectTokensRecursive(XsdSimpleType type, string raw, IXdmNode? at, List<XdmTypedToken> tokens, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxDepth)
            throw new XsdUnsupportedException("simple types nested deeper than " + MaxDepth + " levels");
        switch (type.variety)
        {
            case XsdVariety.List:
            {
                XsdSimpleType? item = ListItemOf(type);
                string normalised = XsdWhiteSpace.Apply(type.EffectiveWhiteSpace(), raw);
                foreach (var token in XsdLexHelper.XmlFields(normalised))
                    if (item != null)
                        CollectTokensRecursive(item, token, at, tokens, depth + 1);
                break;
            }
            case XsdVariety.Union:
            {
                string normalised = XsdWhiteSpace.Apply(type.EffectiveWhiteSpace(), raw);
                XsdSimpleType? member = AcceptingMember(type, normalised, at, this.bridge.Schema.Version);
                // The value was found valid, so a member accepts it: no member here
                // means the unions are nested too deeply to follow
                if (member == null)
                    throw new XsdUnsupportedException("union members nested deeper than " + MaxDepth + " levels");
                CollectTokensRecursive(member, normalised, at, tokens, depth + 1);
                break;
            }
            default:
                tokens.Add(new XdmTypedToken(XsdWhiteSpace.Apply(type.EffectiveWhiteSpace(), raw), BuiltinOf(type), this.bridge.DefinitionOf(type)));
                break;
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The namespace resolver is only consulted for the default namespace and
    /// the prefixes the value uses, which are declared on a detached element
    /// that serves as the namespace context. A value of the absent type (an
    /// unresolved type reference) is not checked and yields one
    /// xs:untypedAtomic token.
    /// </summary>
    public List<XdmTypedToken> Validate(string lexical, Func<string, string>? namespaceResolver)
    {
        XsdSimpleType? simple = GetSimple();
        if (simple == null)
            throw new XdmValidationException("Type " + Describe() + " has no simple content", new InvalidOperationException("no simple content"));
        List<XdmTypedToken> ret = new();
        if (simple == XsdSimpleType.Absent)
        {
            ret.Add(new XdmTypedToken(lexical, new XdmQName(XdmConstants.NsXs, "untypedAtomic", "xs"), this));
            return ret;
        }
        IXdmNode? at = NamespaceContext(lexical, namespaceResolver);
        try
        {
            XsdSimpleTypeValidator.ValidateIn(simple, lexical, at, this.bridge.Schema.Version);
            CollectTokensRecursive(simple, lexical, at, ret, 0);
        }
        catch (XsdInvalidException ex)
        {
            throw new XdmValidationException("'" +
                lexical +
                "' is not a valid value of type " +
                Describe() +
                ": " +
                ex.Error.Message, ex);
        }
        catch (XsdUnsupportedException ex)
        {
            throw new XdmValidationException("'" +
                lexical +
                "' cannot be checked against type " +
                Describe() +
                ": " +
                ex.Message, ex);
        }
        return ret;
    }


    private string Describe()
    {
        return this.name.IsZero ? "(anonymous)" : Name!.EQName;
    }

    /// <summary>
    /// Two definitions are equal if they wrap the same type object, or if both
    /// carry the same global name.
    /// </summary>
    public override bool Equals(object? o)
    {
        if (o == this)
            return true;
        if (o == null || !GetType().Equals(o.GetType()))
            return false;
        XsdTypeDefinition rhs = (XsdTypeDefinition)o;
        if (this.type == rhs.type)
            return true;
        return !this.name.IsZero && this.name.Equals(rhs.name);
    }

    public override int GetHashCode()
    {
        return this.name.IsZero ? RuntimeHelpers.GetHashCode(type) : this.name.GetHashCode();
    }

    public override string ToString()
    {
        return "XsdTypeDefinition[" + Describe() + "]";
    }
}
