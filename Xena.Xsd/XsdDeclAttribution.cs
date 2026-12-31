// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd;

/// <summary>
/// Which declaration governs a child, where its name does not say (go-xslt
/// <code>declmatch.go</code>).
/// 
/// A content model may declare one name in several particles. Element
/// Declarations Consistent makes them share their type, but {nillable}, the
/// value constraint, {disallowed substitutions} and the identity constraints
/// are each declaration's own, and the child is validated against the
/// declaration of the particle it matched (XSD 1.0 section 3.9.4 clause 2.3,
/// the context-determined declaration; XSD 1.1 section 3.8.6.4, the particle the
/// child is attributed to). Unique Particle Attribution makes that particle a
/// function of the children up to it.
/// </summary>
sealed class XsdDeclAttribution
{
    private static readonly XsdDeclAttribution Instance = new XsdDeclAttribution();

    private XsdDeclAttribution()
    {}

    private static bool IsPlain(XsdElementDecl decl)
    {
        return !decl.hasDefault &&
            !decl.hasFixed &&
            decl.constraints.Count == 0 &&
            decl.alternatives.Count == 0;
    }

    /// <summary>
    /// go-xslt <code>interchangeable</code>: whether it makes no difference to a
    /// child of their name which of two declarations governs it. Anything that
    /// would have to be compared further counts as a difference.
    /// </summary>
    internal static bool IsInterchangeable(XsdElementDecl? decl1, XsdElementDecl? decl2)
    {
        if (decl1 == decl2)
            return true;
        if (decl1 == null || decl2 == null)
            return false;
        if (decl1.type != decl2.type ||
            decl1.nillable != decl2.nillable ||
            decl1.@abstract != decl2.@abstract ||
            !IsPlain(decl1) ||
            !IsPlain(decl2))
            return false;
        return decl1.blocked.Equals(decl2.blocked);
    }

    /// <summary>
    /// go-xslt <code>splitNames</code>: the names under which a child of a
    /// content model can be governed by one of several declarations that are not
    /// interchangeable. Walks the particle tree iteratively.
    /// </summary>
    internal static HashSet<XsdName>? SplitNames(XsdSchema schema, XsdParticle? particle, Dictionary<XsdName, XsdElementDecl> decls)
    {
        HashSet<XsdName>? ret = null;
        if (particle != null)
        {
            List<XsdParticle> stack = new();
            stack.Add(particle);
            while (stack.Count != 0)
            {
                XsdParticle p = stack.RemoveLast();
                if (p.term is XsdElementDecl decl)
                {
                    // Fast path: the declaration the map holds for its name
                    if (decl != decls.GetValueOrDefault(decl.name) && !IsInterchangeable(decl, decls.GetValueOrDefault(decl.name)))
                    {
                        if (ret == null)
                            ret = new();
                        ret.Add(decl.name);
                    }
                }
                else
                    if (p.term is XsdModelGroup mg)
                        for (int i = mg.particles.Count - 1; i >= 0; i--)
                            stack.Add(mg.particles[i]);
            }
        }
        if (schema.substMembers.Count == 0)
            return ret;
        // A local declaration beside the head of a substitution group with a
        // member of the same name: the member's global declaration may govern too
        foreach (var entry in decls)
        {
            XsdName name = entry.Key;
            XsdElementDecl? global = schema.elements.Get(name);
            if (global == null || IsInterchangeable(entry.Value, global))
                continue;
            foreach (var head in decls)
                if (!head.Key.Equals(name) && schema.MatchesElementName(head.Value, name))
                {
                    if (ret == null)
                        ret = new();
                    ret.Add(name);
                    break;
                }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>soleDecl</code>: the declaration all particles of a name
    /// that may occur share. Walks the particle tree iteratively.
    /// </summary>
    private static XsdElementDecl? SoleDecl(XsdParticle? particle, XsdName name)
    {
        if (particle == null)
            return null;
        XsdElementDecl? ret = null;
        List<XsdParticle> stack = new();
        stack.Add(particle);
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.max == 0)
                continue;
            if (p.term is XsdElementDecl decl)
            {
                if (decl.name.Equals(name))
                {
                    if (ret != null && ret != decl)
                        return null;
                    ret = decl;
                }
            }
            else
                if (p.term is XsdModelGroup mg)
                    for (int i = mg.particles.Count - 1; i >= 0; i--)
                        stack.Add(mg.particles[i]);
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>attributeDecls</code>: fill the slots of the children named
    /// in the split names of the child model that are still empty with the
    /// declaration of the particle each matched, following the children through
    /// the model's automaton (built once per child model). A slot stays
    /// <code>null</code> where a wildcard took the child or its particle cannot
    /// be told; the caller then goes by the name. It works on children that do
    /// not match the model too: those up to the defect are attributed.
    /// </summary>
    internal static void AttributeDecls(XsdSchema schema, ChildModel model, List<IXdmNode> kids, XsdElementDecl?[] decls)
    {
        HashSet<XsdName>? split = model.split;
        int kidsCount = kids.Count;
        XsdName[] names = new XsdName[kidsCount];
        bool open = false;
        for (int i = 0; i < kidsCount; i++)
        {
            names[i] = XsdInstanceValidator.NameOf(kids[i]);
            if (decls[i] == null && split!.Contains(names[i]))
                open = true;
        }
        if (!open)
            return;
        if (!model.nfaTried)
        {
            model.nfaTried = true;
            model.nfa = XsdExplain.BuildAttributionNfa(model.particle)!;
        }
        XsdExplain.Nfa? nfa = model.nfa;
        if (nfa == null)
        {
            // An xs:all, where a name has one particle (UPA) unless others of the
            // name are prohibited by maxOccurs="0", or a model too large for the
            // automaton: the matcher that decides the content tells which
            // declaration completes it
            for (int i = 0; i < kidsCount; i++)
                if (decls[i] == null && split!.Contains(names[i]))
                {
                    XsdElementDecl? decl = SoleDecl(model.particle, names[i]);
                    if (decl == null && model.particle != null)
                    {
                        decl = XsdContentMatcher.AttributedDecl(schema, model.particle, model.openContent, kids, i)!;
                        if (decl != null && !decl.name.Equals(names[i]))
                        {
                            // A member of the declaration's substitution group
                            decl = schema.elements.Get(names[i])!;
                        }
                    }
                    decls[i] = decl;
                }
            return;
        }
        XsdOpenContent? oc = model.openContent;
        BitSet start = new BitSet();
        start.Set(nfa.start);
        BitSet cur = nfa.Closure(start);
        for (int i = 0; i < kidsCount; i++)
        {
            XsdName name = names[i];
            BitSet elem = new BitSet();
            BitSet wild = new BitSet();
            XsdElementDecl? by = null;
            bool same = true;
            for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
                foreach (var edge in nfa.@out[q])
                {
                    if (!XsdExplain.LabelMatches(schema, edge.Label, name))
                        continue;
                    XsdElementDecl? decl = edge.Label.decl;
                    if (decl == null)
                    {
                        wild.Set(edge.To);
                        continue;
                    }
                    if (!decl.name.Equals(name))
                    {
                        // A member of the declaration's substitution group
                        decl = schema.elements.Get(name);
                    }
                    elem.Set(edge.To);
                    same = same && (by == null || by == decl);
                    by = decl!;
                }
            if (!elem.IsEmpty)
            {
                // An element particle goes before a wildcard (1.1 section 3.8.6.4, note)
                if (same && decls[i] == null)
                    decls[i] = by;
                cur = nfa.Closure(elem);
            }
            else
                if (!wild.IsEmpty)
                    cur = nfa.Closure(wild);
                else
                    if (oc == null || oc.wildcard == null || !oc.wildcard.Matches(name))
                        return;
            // Otherwise open content took the child: the model does not move
        }
    }
}
