// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The read-only schema component model of a compiled XsdSchema (go-xslt
/// <code>model.go</code>). The view classes wrap the compiler's own components,
/// which stay free to change: only what is exposed here is API. A view is
/// immutable and safe for concurrent use; wrappers are created lazily and
/// cached, so the same component always yields the same view object.
/// </summary>
public sealed class XsdSchemaView
{
    /// <summary>Bound for the walks of .getAllUnresolved() over nested types.</summary>
    private const int MaxDepth = 4096;

    private static readonly Comparison<XsdName> NameOrder = (a, b) =>
    {
        var c = string.CompareOrdinal(a.Space, b.Space);
        return c != 0 ? c : string.CompareOrdinal(a.Local, b.Local);
    };

    private readonly XsdSchema schema;
    private readonly ReadWriteLock rWLock = new ReadWriteLock();
    private Dictionary<XsdElementDecl, XsdElementView> elements = new();
    private Dictionary<XsdSimpleType, XsdSimpleTypeView> simpleTypes = new();
    private Dictionary<XsdComplexType, XsdComplexTypeView> complexTypes = new();
    private Dictionary<XsdAttributeDecl, XsdAttributeDeclView> attributes = new();
    private XsdComplexTypeView? anyType;
    /// <summary>The built-in simple types .getType was asked for, by local name.</summary>
    private Dictionary<string, XsdSimpleType> builtins = new();

    /// <summary>
    /// Create the view of a compiled schema. No view object is built here; they
    /// are made on first request.
    /// </summary>
    internal XsdSchemaView(XsdSchema schema)
    {
        this.schema = schema;
    }


    private static List<XsdName> SortedNames<T>(IDictionary<XsdName, T> map)
    {
        List<XsdName> ret = [.. map.Keys];
        ret.Sort(NameOrder);
        return ret;
    }

    /// <summary>
    /// Part of .getAllUnresolved(): add <code>sWhere</code> to the output
    /// if the simple type is the unresolved-reference placeholder
    /// XsdSimpleType.ABSENT, otherwise descend into its base type, list
    /// item type and union member types. Each real type is visited only once per
    /// walk (shared <code>aSeen</code> set), so a type reached a second time from
    /// another place is not reported again; the placeholder itself is never
    /// marked seen and is reported for every place that refers to it. Walks
    /// deeper than <code>MAX_DEPTH</code> and <code>null</code> stop silently.
    /// </summary>
    private static void WalkSimple(XsdSimpleType? type, string where, HashSet<object> seen, SortedSet<string> @out, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type == null || depth > MaxDepth)
            return;
        if (type == XsdSimpleType.Absent)
        {
            @out.Add(where);
            return;
        }
        if (!seen.Add(type))
            return;
        WalkSimple(type.@base, where, seen, @out, depth + 1);
        WalkSimple(type.item, where, seen, @out, depth + 1);
        foreach (var member in type.members)
            WalkSimple(member, where, seen, @out, depth + 1);
    }

    /// <summary>
    /// Part of .getAllUnresolved(): a simple type goes to
    /// ._walkSimple; a complex type not yet seen has its base type, its
    /// simple content type, its particle and the types of its attribute uses
    /// walked. Inside a complex type the place reported becomes the type itself
    /// (<code>type {ns}name</code>, or <code>an anonymous complex type</code>),
    /// and for an attribute use the attribute. Anything else (including
    /// <code>null</code>) is ignored, as is a walk deeper than
    /// <code>MAX_DEPTH</code>.
    /// </summary>
    private static void WalkType(IXsdType? type, string where, HashSet<object> seen, SortedSet<string> @out, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxDepth)
            return;
        if (type is XsdSimpleType st)
            WalkSimple(st, where, seen, @out, depth + 1);
        else
            if (type is XsdComplexType ct)
            {
                if (!seen.Add(ct))
                    return;
                string cTWhere = ct.name.IsZero ? "an anonymous complex type" : "type " + ct.name;
                WalkType(ct.baseType, cTWhere, seen, @out, depth + 1);
                WalkSimple(ct.simpleType, cTWhere, seen, @out, depth + 1);
                WalkParticle(ct.particle, cTWhere, seen, @out, depth + 1);
                foreach (var use in ct.attrUses)
                    WalkSimple(use.decl!.type, "attribute " + use.decl.name, seen, @out, depth + 1);
            }
    }

    /// <summary>
    /// Part of .getAllUnresolved(): for an element declaration not yet
    /// seen its type is walked with <code>element {ns}name</code> as the place;
    /// a model group has each of its particles walked; a wildcard has nothing to
    /// resolve.
    /// </summary>
    private static void WalkParticle(XsdParticle? particle, string where, HashSet<object> seen, SortedSet<string> @out, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null || depth > MaxDepth)
            return;
        if (particle.term is XsdElementDecl decl)
        {
            if (seen.Add(decl))
                WalkType(decl.type, "element " + decl.name, seen, @out, depth + 1);
        }
        else
            if (particle.term is XsdModelGroup mg)
                foreach (var sub in mg.particles)
                    WalkParticle(sub, where, seen, @out, depth + 1);
    }

    internal XsdSchema Schema => this.schema;

    /// <summary>
    /// Get the cached view of an element declaration, creating it on first use
    /// (a read lock for the lookup, the write lock only to create).
    /// </summary>
    internal XsdElementView Element(XsdElementDecl decl)
    {
        XsdElementView? ret = this.rWLock.ReadLockedGet(() => this.elements.GetValueOrDefault(decl));
        if (ret != null)
            return ret;
        return this.rWLock.WriteLockedGet(() => this.elements.ComputeIfAbsent(decl, k => new XsdElementView(this, k)));
    }

    /// <summary>
    /// Get the cached view of an attribute declaration, creating it on first
    /// use.
    /// </summary>
    internal XsdAttributeDeclView Attr(XsdAttributeDecl decl)
    {
        XsdAttributeDeclView? ret = this.rWLock.ReadLockedGet(() => this.attributes.GetValueOrDefault(decl));
        if (ret != null)
            return ret;
        return this.rWLock.WriteLockedGet(() => this.attributes.ComputeIfAbsent(decl, k => new XsdAttributeDeclView(this, k)));
    }

    /// <summary>Get the cached view of a simple type, creating it on first use.</summary>
    internal XsdSimpleTypeView? Simple(XsdSimpleType? type)
    {
        if (type == null)
            return null;
        XsdSimpleTypeView? ret = this.rWLock.ReadLockedGet(() => this.simpleTypes.GetValueOrDefault(type));
        if (ret != null)
            return ret;
        return this.rWLock.WriteLockedGet(() => this.simpleTypes.ComputeIfAbsent(type, k => new XsdSimpleTypeView(this, k)));
    }

    /// <summary>Get the cached view of a complex type, creating it on first use.</summary>
    internal XsdComplexTypeView ComplexType(XsdComplexType type)
    {
        XsdComplexTypeView? ret = this.rWLock.ReadLockedGet(() => this.complexTypes.GetValueOrDefault(type));
        if (ret != null)
            return ret;
        return this.rWLock.WriteLockedGet(() => this.complexTypes.ComputeIfAbsent(type, k => new XsdComplexTypeView(this, k)));
    }


    internal XsdComplexTypeView AnyTypeView()
    {
        XsdComplexTypeView? ret = this.rWLock.ReadLockedGet(() => this.anyType);
        if (ret != null)
            return ret;
        return this.rWLock.WriteLockedGet(() => {
            if (this.anyType == null)
            {
                XsdComplexType any = new XsdComplexType(XsdComplexType.AnyTypeName);
                any.kind = XsdContentKind.Mixed;
                XsdModelGroup seq = new XsdModelGroup(XsdCompositor.Sequence);
                seq.particles.Add(new XsdParticle(0, XsdConstants.Unbounded, XsdWildcard.AnyLax()));
                any.particle = new XsdParticle(1, 1, seq);
                any.attrWildcard = XsdWildcard.AnyLax();
                this.anyType = new XsdComplexTypeView(this, any);
            }
            return this.anyType;
        });
    }


    internal IXsdTypeDefinitionView? TypeDef(IXsdType? type)
    {
        if (type is XsdSimpleType st)
            return Simple(st);
        if (type is XsdComplexType ct)
        {
            // The compiler creates xs:anyType for every reference: one view
            if (ct.IsAnyType && !this.schema.types.ContainsKey(ct.name))
                return AnyTypeView();
            return ComplexType(ct);
        }
        return null;
    }

    /// <summary>
    /// Build a new (uncached) view of a wildcard. An empty namespace mode is
    /// exposed as XsdWildcard.NS_ANY; the namespace list is copied.
    /// </summary>
    internal static XsdWildcardView Wildcard(XsdWildcard wc)
    {
        string mode = wc.nsMode.Length == 0 ? XsdWildcard.NsAny : wc.nsMode;
        return new XsdWildcardView(mode, wc.namespaces.Clone(), wc.process);
    }

    /// <summary>
    /// Build a new view of a particle. The particle view itself is not cached:
    /// its documentation is copied (empty if the particle has none), an element
    /// term becomes the cached element view, a model group a new
    /// XsdModelGroupView over the views of its particles (built
    /// recursively), and a wildcard a new XsdWildcardView.
    /// </summary>
    internal XsdParticleView Particle(XsdParticle particle)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdDocumentation> docs = particle.docs == null ? new()
                                                                                                                                                          : particle.docs.Clone();
        IXsdTermView term;
        if (particle.term is XsdElementDecl decl)
            term = Element(decl);
        else
            if (particle.term is XsdModelGroup mg)
            {
                List<XsdParticleView> particles = new();
                foreach (var sub in mg.particles)
                    particles.Add(Particle(sub));
                term = new XsdModelGroupView(mg.compositor, particles);
            }
            else
                term = Wildcard((XsdWildcard)particle.term);
        return new XsdParticleView(docs, particle.min, particle.max, term);
    }

    /// <summary>Get all global element declarations.</summary>
    public List<XsdElementView> AllGlobalElements
    {
        get
        {
            List<XsdElementView> ret = new();
            foreach (var name in SortedNames(this.schema.elements))
                ret.Add(Element(this.schema.elements.Get(name)!));
            return ret;
        }
    }

    /// <summary>Get all named type definitions.</summary>
    public List<IXsdTypeDefinitionView> AllGlobalTypes
    {
        get
        {
            List<IXsdTypeDefinitionView> ret = new();
            foreach (var name in SortedNames(this.schema.types))
            {
                IXsdTypeDefinitionView? view = TypeDef(this.schema.types.Get(name));
                if (view != null)
                    ret.Add(view);
            }
            return ret;
        }
    }

    /// <summary>Get all global attribute declarations.</summary>
    public List<XsdAttributeDeclView> AllGlobalAttributes
    {
        get
        {
            List<XsdAttributeDeclView> ret = new();
            foreach (var name in SortedNames(this.schema.attributes))
                ret.Add(Attr(this.schema.attributes.Get(name)!));
            return ret;
        }
    }

    /// <summary>Find a global element declaration by name.</summary>
    public XsdElementView? GetElement(XsdName name)
    {
        XsdElementDecl? decl = this.schema.elements.Get(name);
        return decl == null ? null : Element(decl);
    }

    /// <summary>Find a named type definition by name.</summary>
    public IXsdTypeDefinitionView? GetType(XsdName name)
    {
        IXsdType? type = this.schema.types.Get(name);
        if (type != null)
            return TypeDef(type);
        if (XsdConstants.NsXs.Equals(name.Space))
        {
            string local = name.Local;
            if ("anyType".Equals(local))
                return AnyTypeView();
            // xs:untypedAtomic and xs:untyped are XDM types, no XML Schema types
            if ("untypedAtomic".Equals(local) || "untyped".Equals(local))
                return null;
            // Every built-in simple type of the schema's version: the lists
            // (xs:NMTOKENS), xs:anySimpleType; no 1.1 type in a 1.0 schema. One
            // type, and so one view, per name
            XsdSimpleType? builtin = this.rWLock.ReadLockedGet(() => this.builtins.GetValueOrDefault(local));
            if (builtin == null)
            {
                XsdSimpleType? @new = XsdCompiler.BuiltinSimpleType(local, this.schema.version);
                if (@new == null)
                    return null;
                builtin = this.rWLock.WriteLockedGet(() => this.builtins.ComputeIfAbsent(local, k => @new));
            }
            return Simple(builtin);
        }
        return null;
    }

    /// <summary>Get the global elements that may substitute for a head element.</summary>
    public List<XsdElementView> GetAllSubstitutionMembers(XsdName head)
    {
        HashSet<XsdElementDecl> seen = new();
        List<XsdElementDecl> decls = new();
        List<XsdName> stack = new();
        stack.Add(head);
        while (stack.Count != 0)
        {
            XsdName cur = stack.RemoveLast();
            foreach (var member in this.schema.SubstMembersOf(cur))
                if (seen.Add(member))
                {
                    decls.Add(member);
                    stack.Add(member.name);
                }
        }
        decls.Sort((a, b) => NameOrder(a.name, b.name));
        List<XsdElementView> ret = new();
        foreach (var decl in decls)
            ret.Add(Element(decl));
        return ret;
    }

    /// <summary>
    /// The declarations whose type (or list item, union member, base) reference
    /// names a type the schema does not define. The compiler accepts such a
    /// schema (XSD 1.0 missing sub-components); the error surfaces at validation
    /// time, but a tool walking the model must be told.
    /// </summary>
    public List<string> AllUnresolved
    {
        get
        {
            SortedSet<string> @out = new(StringComparer.Ordinal);
            HashSet<object> seen = new();
            foreach (var name in SortedNames(this.schema.elements))
            {
                XsdElementDecl? decl = this.schema.elements.Get(name);
                seen.Add(decl!);
                WalkType(decl!.type, "element " + decl.name, seen, @out, 0);
            }
            foreach (var name in SortedNames(this.schema.types))
                WalkType(this.schema.types.Get(name), "type " + name, seen, @out, 0);
            foreach (var name in SortedNames(this.schema.attributes))
                WalkSimple(this.schema.attributes.Get(name)!.type, "attribute " + name, seen, @out, 0);
            return new(@out);
        }
    }

    public override string ToString()
    {
        return "XsdSchemaView[" + this.schema + "]";
    }
}
