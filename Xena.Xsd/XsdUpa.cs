// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd;

/// <summary>
/// Unique Particle Attribution (go-xslt <code>upa.go</code>). A content model
/// must be deterministic: at any point an element must be attributable to a
/// single particle without lookahead. It is checked with a Glushkov position
/// automaton; each element or wildcard particle is a "position". The model is
/// UPA-valid if no reachable decision set (the first set of the model, or the
/// follow set of any position) contains two distinct element positions with the
/// same expanded name.
/// 
/// The check is deliberately conservative: it flags collisions between element
/// positions whose match-name sets overlap (the declaration's own name plus its
/// transitive substitution-group members, honouring abstract and blocking) and,
/// in 1.0, wildcard against element overlap.
/// 
/// </summary>
sealed class XsdUpa
{
    /// <summary>Node budget of the unfolding, as in go-xslt.</summary>
    private static readonly int UnfoldBudget = 1 << 17;

    /// <summary>
    /// One unfolding run: a structurally identical copy of the content model in
    /// which every particle and model group is a fresh object, so that one named
    /// model group reached through two group references contributes two distinct
    /// sets of positions (go-xslt <code>upaUnfold</code>). Only the particle and
    /// group spine is duplicated; element and wildcard terms stay shared. A cyclic
    /// group reference keeps its cycle.
    /// </summary>
    private sealed class Unfolder
    {
        private Dictionary<XsdModelGroup, XsdParticle> active = new();
        internal int budget = UnfoldBudget;
        /// <summary>
        /// Per particle of a second copy of a group written out twice, its twin in
        /// the first copy; <code>null</code> while no group was written out twice.
        /// </summary>
        internal Dictionary<XsdParticle, XsdParticle>? twins;
        /// <summary>The unfolded model, or the original when the budget ran out.</summary>
        internal XsdParticle? result;

        /// <summary>
        /// go-xslt <code>pair</code>: record the particles of a copy as the twins of
        /// those of the first copy of the same particle.
        /// </summary>
        private void Pair(XsdParticle first, XsdParticle second, HashSet<XsdModelGroup> open, int depth)
        {
            XsdModelLimits.CheckDepth(depth);
            XsdParticle? orig = this.twins!.GetValueOrDefault(first);
            XsdParticle a = orig != null ? orig : first;
            this.twins![second] = a;
            if (!(a.term is XsdModelGroup ga) ||
                !(second.term is XsdModelGroup gb) ||
                !open.Add(gb))
                return;
            int count = Math.Min(ga.particles.Count, gb.particles.Count);
            for (int i = 0; i < count; i++)
                Pair(ga.particles[i], gb.particles[i], open, depth + 1);
        }

        /// <summary>
        /// Copy one particle and, recursively, the model group it holds. Every call
        /// spends one unit of the node budget; once the budget is used up the particle
        /// is returned as it is (shared, not copied). A non-group term is copied as a
        /// new particle around the same term. A model group that is already being
        /// unfolded higher up on the current path is not entered again: the particle
        /// copied for it there is returned, so that a cyclic group reference becomes a
        /// cycle in the copy as well.
        /// </summary>
        internal XsdParticle? Unfold(XsdParticle? particle, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (particle == null)
                return null;
            XsdModelLimits.CheckDepth(depth);
            if (particle.term is XsdModelGroup fixedMG &&
                particle.max > 1 &&
                particle.min == particle.max &&
                !this.active.ContainsKey(fixedMG))
            {
                // A group that occurs a fixed number of times, more than once, is
                // written out twice: what follows its last child is another round of
                // it, or what comes after the group, and the number of rounds read
                // says which, so the two are no competitors. In the second copy each
                // particle is the twin of its original, which is one particle of the
                // schema, no competitor either
                XsdParticle once = new XsdParticle(1, 1, fixedMG);
                XsdParticle? a = Unfold(once, depth + 1);
                XsdParticle? b = Unfold(once, depth + 1);
                if (this.budget > 0)
                {
                    if (this.twins == null)
                        this.twins = new();
                    Pair(a!, b!, new(ReferenceEqualityComparer.Instance), depth + 1);
                }
                XsdModelGroup seq = new XsdModelGroup(XsdCompositor.Sequence);
                seq.particles.Add(a!);
                seq.particles.Add(b!);
                return new XsdParticle(1, 1, seq);
            }
            if (this.budget <= 0)
                return particle;
            this.budget--;
            XsdParticle @new = new XsdParticle(particle.min, particle.max, particle.term);
            if (!(particle.term is XsdModelGroup mg))
                return @new;
            XsdParticle? prev = this.active.GetValueOrDefault(mg);
            if (prev != null)
                return prev;
            this.active[mg] = @new;
            try
            {
                XsdModelGroup newMG = new XsdModelGroup(mg.compositor);
                @new.term = newMG;
                foreach (var sub in mg.particles)
                    newMG.particles.Add(Unfold(sub, depth + 1)!);
                return @new;
            }
            finally
            {
                this.active.Remove(mg);
            }
        }
    }

    private static readonly XsdUpa Instance = new XsdUpa();

    private XsdUpa()
    {}

    /// <summary>
    /// Whether a particle can match the empty sequence (go-xslt
    /// <code>upaNullable</code>): <code>null</code> and every particle with
    /// <code>minOccurs=0</code> are nullable; an element or wildcard particle with
    /// a positive minimum is not. A choice is nullable if one of its particles is,
    /// an empty choice is not (it matches nothing); a sequence or all group is
    /// nullable if all of its particles are, so an empty one is. A model group
    /// already on the current path (a cyclic reference) counts as not nullable.
    /// </summary>
    private static bool NullableSeen(XsdParticle? particle, HashSet<XsdModelGroup> seen, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null || particle.min == 0)
            return true;
        if (!(particle.term is XsdModelGroup mg))
            return false;
        XsdModelLimits.CheckDepth(depth);
        // A cyclic model group is not finitely nullable
        if (!seen.Add(mg))
            return false;
        try
        {
            if (mg.compositor == XsdCompositor.Choice)
            {
                foreach (var sub in mg.particles)
                    if (NullableSeen(sub, seen, depth + 1))
                        return true;
                // An empty choice matches nothing, not even the empty sequence
                return false;
            }
            foreach (var sub in mg.particles)
                if (!NullableSeen(sub, seen, depth + 1))
                    return false;
            return true;
        }
        finally
        {
            seen.Remove(mg);
        }
    }

    /// <summary>
    /// Unfold the content model with a fresh Unfolder so that every group
    /// reference contributes its own positions. If the node budget runs out the
    /// original, shared tree is checked instead of a partial copy, as go-xslt does.
    /// </summary>
    private static Unfolder UnfoldImpl(XsdParticle root)
    {
        Unfolder unfolder = new Unfolder();
        XsdParticle? unfolded = unfolder.Unfold(root, 0);
        // Budget exhausted: check the shared tree, as go-xslt does
        if (unfolder.budget <= 0 || unfolded == null)
        {
            unfolder.result = root;
            unfolder.twins = null;
        }
        else
            unfolder.result = unfolded;
        return unfolder;
    }

    /// <summary>
    /// Collect the first positions of a particle (Glushkov first set): the element
    /// and wildcard particles that can match the first child. A particle with
    /// <code>maxOccurs=0</code> contributes nothing. For a sequence the members are
    /// taken from the left up to and including the first one that is not
    /// nullable; for a choice or all group every
    /// member contributes. A model group already on the current path is skipped.
    /// Positions may be added more than once.
    /// </summary>
    private static void First(XsdParticle? particle, List<XsdParticle> @out, HashSet<XsdModelGroup> seen, int depth)
    {
        // A maxOccurs=0 particle matches nothing
        if (particle == null || particle.max == 0)
            return;
        if (particle.term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (!seen.Add(mg))
                return;
            try
            {
                if (mg.compositor == XsdCompositor.Sequence)
                {
                    foreach (var sub in mg.particles)
                    {
                        First(sub, @out, seen, depth + 1);
                        if (!UpaNullable(sub))
                            break;
                    }
                }
                else
                {
                    foreach (var sub in mg.particles)
                        First(sub, @out, seen, depth + 1);
                }
            }
            finally
            {
                seen.Remove(mg);
            }
        }
        else
            @out.Add(particle);
    }

    /// <summary>
    /// Collect the last positions of a particle (Glushkov last set): the element
    /// and wildcard particles that can match the last child. The mirror image of
    /// ._first: a sequence is walked from the right up to and including the
    /// first member that is not nullable.
    /// </summary>
    private static void Last(XsdParticle? particle, List<XsdParticle> @out, HashSet<XsdModelGroup> seen, int depth)
    {
        // A maxOccurs=0 particle matches nothing
        if (particle == null || particle.max == 0)
            return;
        if (particle.term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (!seen.Add(mg))
                return;
            try
            {
                if (mg.compositor == XsdCompositor.Sequence)
                {
                    for (int i = mg.particles.Count - 1; i >= 0; i--)
                    {
                        XsdParticle sub = mg.particles[i];
                        Last(sub, @out, seen, depth + 1);
                        if (!UpaNullable(sub))
                            break;
                    }
                }
                else
                {
                    foreach (var sub in mg.particles)
                        Last(sub, @out, seen, depth + 1);
                }
            }
            finally
            {
                seen.Remove(mg);
            }
        }
        else
            @out.Add(particle);
    }


    private static List<XsdParticle> FirstOf(XsdParticle particle)
    {
        List<XsdParticle> ret = new();
        First(particle, ret, new(), 0);
        return ret;
    }


    private static List<XsdParticle> LastOf(XsdParticle particle)
    {
        List<XsdParticle> ret = new();
        Last(particle, ret, new(), 0);
        return ret;
    }

    private static void AddFollow(Dictionary<XsdParticle, List<XsdParticle>> follow, XsdParticle from, List<XsdParticle> to)
    {
        follow.ComputeIfAbsent(from, k => new()).AddRange(to);
    }

    /// <summary>
    /// Build the follow sets of all positions in a particle (Glushkov follow
    /// relation): for each position, the positions that may match the next child.
    /// In a sequence, the last positions of each member are followed by the first
    /// positions of the next members, up to and including the first one that is not
    /// nullable. In an all group, the last positions of each member are followed by
    /// the first positions of every other member. A choice adds no edges between
    /// its members. The members are then walked recursively; a model group already
    /// on the current path is skipped. Finally a particle that can repeat
    /// (<code>maxOccurs</code> unbounded, or above 1 and different from
    /// <code>minOccurs</code>) gets loop edges from its last to its first
    /// positions; a fixed count such as <code>b{2,2}</code> gets none, because it
    /// never offers a choice between looping and leaving. A particle with
    /// <code>maxOccurs=0</code> contributes nothing.
    /// </summary>
    private static void Follow(XsdParticle? particle, Dictionary<XsdParticle, List<XsdParticle>> follow, HashSet<XsdModelGroup> seen, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // A maxOccurs=0 particle contributes no positions
        if (particle == null || particle.max == 0)
            return;
        if (particle.term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (!seen.Add(mg))
                return;
            try
            {
                List<XsdParticle> parts = mg.particles;
                switch (mg.compositor)
                {
                    case XsdCompositor.Sequence:
                        for (int i = 0; i < parts.Count; i++)
                        {
                            List<XsdParticle> lastI = LastOf(parts[i]);
                            List<XsdParticle> firstNext = new();
                            for (int j = i + 1; j < parts.Count; j++)
                            {
                                First(parts[j], firstNext, new(), 0);
                                if (!UpaNullable(parts[j]))
                                    break;
                            }
                            foreach (var last in lastI)
                                AddFollow(follow, last, firstNext);
                        }
                        break;
                    case XsdCompositor.All:
                        // In an all group any member may follow any other
                        for (int i = 0; i < parts.Count; i++)
                        {
                            List<XsdParticle> lastI = LastOf(parts[i]);
                            for (int j = 0; j < parts.Count; j++)
                            {
                                if (i == j)
                                    continue;
                                List<XsdParticle> firstJ = FirstOf(parts[j]);
                                foreach (var last in lastI)
                                    AddFollow(follow, last, firstJ);
                            }
                        }
                        break;
                    default:
                        break;
                }
                foreach (var sub in parts)
                    Follow(sub, follow, seen, depth + 1);
            }
            finally
            {
                seen.Remove(mg);
            }
        }
        // A repeatable particle can loop: its last positions are followed by its
        // first. A counted particle with min == max never offers a loop-versus-exit
        // choice, so no loop edge there (mgZ005: b{2,2} followed by b{1,1} is valid)
        if (particle.max == XsdConstants.Unbounded ||
            (particle.max > 1 && particle.min != particle.max))
        {
            List<XsdParticle> first = FirstOf(particle);
            foreach (var last in LastOf(particle))
                AddFollow(follow, last, first);
        }
    }

    private static bool AnyNSOutside(List<string> list, List<string> excluded)
    {
        foreach (var ns in list)
            if (!excluded.Contains(ns))
                return true;
        return false;
    }

    /// <summary>
    /// go-xslt <code>upaMatchNames</code>: the set of element names a position can
    /// match: its own name (unless abstract) plus every transitive
    /// substitution-group member it permits. Expansion applies only to the global
    /// declaration a head actually is.
    /// </summary>
    internal static HashSet<XsdName> UpaMatchNames(XsdSchema schema, XsdElementDecl decl, Dictionary<XsdElementDecl, HashSet<XsdName>> cache)
    {
        HashSet<XsdName>? cached = cache.GetValueOrDefault(decl);
        if (cached != null)
            return cached;
        HashSet<XsdName> names = new();
        cache[decl] = names;
        if (!decl.@abstract)
            names.Add(decl.name);
        if (schema.elements.Get(decl.name) != decl)
            return names;
        HashSet<XsdName> seen = new();
        List<XsdName> stack = new();
        stack.Add(decl.name);
        while (stack.Count != 0)
        {
            XsdName head = stack.RemoveLast();
            foreach (var member in schema.SubstMembersOf(head))
            {
                if (!seen.Add(member.name))
                    continue;
                // 1.1 counts abstract members for schema-time UPA too (bug 4337);
                // 1.0 keeps the exclusion (elemZ028 family)
                if ((!member.@abstract || schema.version == XsdVersion.V11) &&
                    schema.SubstitutionAllowed(decl, member))
                    names.Add(member.name);
                stack.Add(member.name);
            }
        }
        return names;
    }

    /// <summary>
    /// go-xslt <code>wildcardsOverlap</code>: whether two wildcards can admit a
    /// common name. Deliberately conservative: only the namespace constraint is
    /// considered, and a union wildcard counts as overlapping nothing.
    /// </summary>
    internal static bool WildcardsOverlap(XsdWildcard a, XsdWildcard b)
    {
        if (a.parts.Count != 0 || b.parts.Count != 0)
            return false;
        bool aAny = XsdWildcard.NsAny.Equals(a.nsMode);
        bool bAny = XsdWildcard.NsAny.Equals(b.nsMode);
        bool aList = XsdWildcard.NsList.Equals(a.nsMode);
        bool bList = XsdWildcard.NsList.Equals(b.nsMode);
        bool aOther = XsdWildcard.NsOther.Equals(a.nsMode);
        bool bOther = XsdWildcard.NsOther.Equals(b.nsMode);
        if (aAny || bAny)
        {
            // Refinement for 1.1 notNamespace: an ##any wildcard excluding a finite
            // namespace list still shares infinitely many namespaces with anything
            // except another finite list; only there must a listed namespace survive
            if (aAny && bList)
                return AnyNSOutside(b.namespaces, a.notNS);
            if (bAny && aList)
                return AnyNSOutside(a.namespaces, b.notNS);
            return true;
        }
        if (aList && bList)
        {
            foreach (var ns in a.namespaces)
                if (b.namespaces.Contains(ns))
                    return true;
            return false;
        }
        if (aOther && bOther)
            return true;
        if (aOther)
        {
            foreach (var ns in b.namespaces)
                if (!ns.Equals(a.targetNS) && ns.Length != 0)
                    return true;
            return false;
        }
        // b is "other", a is "list"
        foreach (var ns in a.namespaces)
            if (!ns.Equals(b.targetNS) && ns.Length != 0)
                return true;
        return false;
    }

    /// <summary>
    /// Check one decision set (the first set of the model or the follow set of a
    /// position) for competing positions. Two different element positions that can
    /// match the same name (.upaMatchNames) collide. Two different wildcard
    /// positions collide if they overlap, in both XSD
    /// versions. In XSD 1.0 a wildcard also collides with any element position of
    /// the set whose match names it admits; in 1.1 the element declaration wins
    /// that competition, so it is no error.
    /// </summary>
    private static void NoCollision(XsdSchema schema, List<XsdParticle> rawSet, Dictionary<XsdParticle, XsdParticle>? twins, Dictionary<XsdElementDecl, HashSet<XsdName>> namesCache)
    {
        // A twin stands for its original: one particle of the schema
        List<XsdParticle> set;
        if (twins == null)
            set = rawSet;
        else
        {
            set = new(rawSet.Count);
            foreach (var pos in rawSet)
            {
                XsdParticle? orig = twins.GetValueOrDefault(pos);
                set.Add(orig != null ? orig : pos);
            }
        }
        Dictionary<XsdName, XsdParticle> byName = new();
        List<XsdParticle> wilds = new();
        foreach (var pos in set)
        {
            if (pos.term is XsdElementDecl decl)
            {
                foreach (var name in UpaMatchNames(schema, decl, namesCache))
                {
                    XsdParticle? prev = byName.GetValueOrDefault(name);
                    if (prev != null && prev != pos)
                        throw XsdInvalidException.Invalid("cos-nonambig", "content model is not deterministic (UPA): element " + name);
                    byName[name] = pos;
                }
            }
            else
                if (pos.term is XsdWildcard wc)
                {
                    // Wildcard against wildcard competition violates UPA in both
                    // versions; 1.1 only made wildcards weak against element declarations
                    foreach (var other in wilds)
                    {
                        if (other == pos)
                            continue;
                        if (WildcardsOverlap((XsdWildcard)other.term, wc))
                            throw XsdInvalidException.Invalid("cos-nonambig", "content model is not deterministic (UPA): overlapping wildcards");
                    }
                    if (schema.version == XsdVersion.V10)
                    {
                        // Element against wildcard overlap (1.0 only; in 1.1 the element
                        // declaration wins the competition): a wildcard admitting a sibling
                        // element position's name competes with it, substitution members
                        // included
                        foreach (var ePos in set)
                        {
                            if (!(ePos.term is XsdElementDecl ed) || ePos == pos)
                                continue;
                            foreach (var name in UpaMatchNames(schema, ed, namesCache))
                                if (wc.Matches(name))
                                    throw XsdInvalidException.Invalid("cos-nonambig", "content model is not deterministic (UPA): element " +
                                        name +
                                        " vs wildcard");
                        }
                    }
                    wilds.Add(pos);
                }
        }
    }

    /// <summary>
    /// go-xslt <code>checkUPA</code> for one effective content model. The loader
    /// calls it for every complex type, named and anonymous, with
    /// XsdSchema.effectiveParticle(XsdComplexType) (go-xslt
    /// <code>checkAllUPA</code>).
    /// </summary>
    internal static void CheckUPA(XsdSchema schema, XsdParticle? root)
    {
        if (root == null)
            return;
        Unfolder unfolder = UnfoldImpl(root);
        XsdParticle? unfolded = unfolder.result;
        Dictionary<XsdParticle, XsdParticle>? twins = unfolder.twins;
        Dictionary<XsdParticle, List<XsdParticle>> follow = new();
        Follow(unfolded, follow, new(), 0);

        List<XsdParticle> first = FirstOf(unfolded!);
        Dictionary<XsdElementDecl, HashSet<XsdName>> namesCache = new();
        NoCollision(schema, first, twins, namesCache);
        foreach (var set in follow.Values)
            NoCollision(schema, set, twins, namesCache);
    }

    /// <summary>go-xslt <code>upaNullable</code>.</summary>
    internal static bool UpaNullable(XsdParticle? particle)
    {
        return NullableSeen(particle, new(), 0);
    }
}
