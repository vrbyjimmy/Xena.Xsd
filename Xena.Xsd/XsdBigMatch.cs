// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Large-instance counting matcher (go-xslt <code>bigmatch.go</code>). The
/// memoised position-set matcher of XsdContentMatcher costs roughly
/// O(P*N^2) and gives no verdict above 600 children; this is a linear greedy
/// interpreter with occurrence counters. It is sound only for name-deterministic
/// models, so a static pre-scan declines everything it cannot prove (xs:all,
/// cyclic group references, overlapping choice branches, wildcard against
/// element competition); a declined model gets no verdict from here.
/// </summary>
sealed class XsdBigMatch
{
    /// <summary>The names and wildcards an iteration of a particle can start with.</summary>
    private sealed class First
    {
        internal readonly HashSet<XsdName> names = new();
        internal readonly List<XsdWildcard> wilds = new();
    }

    /// <summary>
    /// The static pre-scan (go-xslt <code>bigDeterministic</code>): it accepts
    /// only models the greedy interpreter is provably exact on.
    /// </summary>
    private sealed class Scan
    {
        private readonly XsdSchema schema;
        private readonly List<XsdElementDecl> elems = new();
        private readonly List<XsdWildcard> wilds = new();
        private Dictionary<XsdElementDecl, HashSet<XsdName>> cache = new();
        private readonly HashSet<XsdModelGroup> seen = new();
        private bool ok = true;

        internal Scan(XsdSchema schema)
        {
            this.schema = schema;
        }

        /// <summary>
        /// Add to <code>aFirst</code> what one iteration of a particle can start
        /// with: for an element declaration every name it matches (its own unless
        /// abstract, and those of the substitution group members it permits, via
        /// XsdUpa.upaMatchNames),
        /// for a wildcard the wildcard itself, for a choice the first sets of all
        /// branches, for a sequence the first sets of its members up to and
        /// including the first member that is not nullable. A particle with
        /// <code>maxOccurs=0</code> adds nothing, and a model group already on the
        /// current path (a cyclic group reference) is not entered again. An
        /// <code>xs:all</code> group is treated like a sequence; the pre-scan
        /// declines it anyway.
        /// </summary>
        private void CollectFirst(XsdParticle? particle, First first, HashSet<XsdModelGroup> seen, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (particle == null || particle.max == 0)
                return;
            if (particle.term is XsdElementDecl decl)
                first.names.UnionWith(XsdUpa.UpaMatchNames(this.schema, decl, this.cache));
            else
                if (particle.term is XsdWildcard wc)
                    first.wilds.Add(wc);
                else
                    if (particle.term is XsdModelGroup mg)
                    {
                        XsdModelLimits.CheckDepth(depth);
                        if (!seen.Add(mg))
                            return;
                        try
                        {
                            if (mg.compositor == XsdCompositor.Choice)
                            {
                                foreach (var branch in mg.particles)
                                    CollectFirst(branch, first, seen, depth + 1);
                                return;
                            }
                            // Sequence: the nullable prefix
                            foreach (var sub in mg.particles)
                            {
                                CollectFirst(sub, first, seen, depth + 1);
                                if (!XsdUpa.UpaNullable(sub))
                                    return;
                            }
                        }
                        finally
                        {
                            seen.Remove(mg);
                        }
                    }
        }

        /// <summary>
        /// Whether the greedy interpreter can pick a choice branch from the next
        /// child's name alone: no two branches may share a first name, a
        /// wildcard first in one branch may not match a first name of another,
        /// and two branches that both start with a wildcard are declined without
        /// comparing the wildcards.
        /// </summary>
        private bool ChoiceBranchesDisjoint(XsdModelGroup mg, int depth)
        {
            List<First> firsts = new();
            foreach (var branch in mg.particles)
            {
                First first = new First();
                CollectFirst(branch, first, new(), depth);
                firsts.Add(first);
            }
            for (int i = 0; i < firsts.Count; i++)
            {
                First fi = firsts[i];
                for (int j = i + 1; j < firsts.Count; j++)
                {
                    First fj = firsts[j];
                    foreach (var name in fi.names)
                        if (fj.names.Contains(name))
                            return false;
                    // Wildcard against wildcard first overlap: stay conservative
                    if (fi.wilds.Count != 0 && fj.wilds.Count != 0)
                        return false;
                    foreach (var wc in fi.wilds)
                        foreach (var name in fj.names)
                            if (wc.Matches(name))
                                return false;
                    foreach (var wc in fj.wilds)
                        foreach (var name in fi.names)
                            if (wc.Matches(name))
                                return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Walk the particle tree once, collecting every element declaration and
        /// wildcard that can occur (particles with <code>maxOccurs=0</code> are
        /// skipped), and clear the OK flag (stopping the walk) on an
        /// <code>xs:all</code> group, on a model group that is reached again on
        /// its own path (cyclic group reference), and on a choice whose branches
        /// are not disjoint (._choiceBranchesDisjoint).
        /// </summary>
        private void Walk(XsdParticle? particle, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (particle == null || particle.max == 0 || !this.ok)
                return;
            if (particle.term is XsdElementDecl decl)
                this.elems.Add(decl);
            else
                if (particle.term is XsdWildcard wc)
                    this.wilds.Add(wc);
                else
                    if (particle.term is XsdModelGroup mg)
                    {
                        XsdModelLimits.CheckDepth(depth);
                        if (mg.compositor == XsdCompositor.All)
                        {
                            this.ok = false;
                            return;
                        }
                        // Cyclic group reference: not provably deterministic
                        if (!this.seen.Add(mg))
                        {
                            this.ok = false;
                            return;
                        }
                        if (mg.compositor == XsdCompositor.Choice && !ChoiceBranchesDisjoint(mg, depth + 1))
                        {
                            this.ok = false;
                            return;
                        }
                        foreach (var sub in mg.particles)
                            Walk(sub, depth + 1);
                        this.seen.Remove(mg);
                    }
        }

        /// <summary>
        /// Run the pre-scan over a content model. Besides the checks of
        /// ._walk, the model is declined if any wildcard anywhere in it
        /// matches a name of any element declaration anywhere in it (including
        /// substitution group members), since the greedy run could then give an
        /// element to the wrong particle. An instance of this class is meant for
        /// one scan only.
        /// </summary>
        internal bool Run(XsdParticle root)
        {
            Walk(root, 0);
            if (!this.ok)
                return false;
            foreach (var wc in this.wilds)
                foreach (var decl in this.elems)
                    foreach (var name in XsdUpa.UpaMatchNames(this.schema, decl, this.cache))
                        if (wc.Matches(name))
                            return false;
            return true;
        }
    }

    /// <summary>
    /// One greedy counting run (go-xslt <code>bigRun</code>); unsure records that
    /// an invalid outcome might be an artefact of the greedy iteration allocation.
    /// </summary>
    internal sealed class Run
    {
        private readonly XsdSchema schema;
        private readonly XsdName[] names;
        private bool unsure;

        internal Run(XsdSchema schema, List<IXdmNode> kids)
        {
            this.schema = schema;
            this.names = XsdContentMatcher.NamesOf(kids);
        }

        internal bool IsUnsure => this.unsure;

        /// <summary>Run one iteration of a term at a position.</summary>
        private int Term(IXsdTerm term, int pos)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (term is XsdElementDecl decl)
                return pos < this.names.Length && this.schema.MatchesElementName(decl, this.names[pos]) ? pos + 1 : -1;
            if (term is XsdWildcard wc)
                return pos < this.names.Length && wc.Matches(this.names[pos]) ? pos + 1 : -1;
            if (term is XsdModelGroup mg)
            {
                if (mg.compositor == XsdCompositor.Choice)
                {
                    // The pre-scan guarantees at most one branch can start with the
                    // current name
                    if (pos < this.names.Length)
                    {
                        XsdName name = this.names[pos];
                        foreach (var branch in mg.particles)
                            if (branch.max != 0 && FirstAcceptsTerm(this.schema, branch.term, name, 0))
                                return Particle(branch, pos);
                    }
                    // No branch starts here: the choice matches the empty sequence if
                    // some branch can
                    foreach (var branch in mg.particles)
                        if (branch.min == 0 || (branch.max != 0 && NullableTerm(branch.term)))
                            return pos;
                    return -1;
                }
                // Sequence (xs:all is declined by the pre-scan)
                int cur = pos;
                foreach (var sub in mg.particles)
                {
                    cur = Particle(sub, cur);
                    if (cur < 0)
                        return -1;
                }
                return cur;
            }
            return -1;
        }

        /// <summary>
        /// Consume the children from a position greedily for a particle: while
        /// another iteration of the term can start with the current child's name
        /// (and the counter allows), run it; a started iteration that fails is a
        /// definitive mismatch, deterministic models commit on the first symbol.
        /// </summary>
        internal int Particle(XsdParticle? particle, int startPos)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            // A maxOccurs=0 particle matches nothing
            if (particle == null || particle.max == 0)
                return startPos;
            int pos = startPos;
            int count = 0;
            while (true)
            {
                if (particle.max != XsdConstants.Unbounded && count >= particle.max)
                {
                    // Cut off at maxOccurs while the next child could still start another
                    // iteration: with max > 1 a different allocation could have left
                    // room (max == 1 has nothing to reallocate, UPA guarantees no other
                    // position wants the name, particlesZ036_a)
                    if (particle.max > 1 &&
                        pos < this.names.Length &&
                        FirstAcceptsTerm(this.schema, particle.term, this.names[pos], 0))
                        this.unsure = true;
                    break;
                }
                if (pos >= this.names.Length || !FirstAcceptsTerm(this.schema, particle.term, this.names[pos], 0))
                    break;
                int @new = Term(particle.term, pos);
                if (@new < 0)
                    return -1;
                // A nullable term consumed nothing; more iterations are pointless
                if (@new == pos)
                    break;
                pos = @new;
                count++;
            }
            if (count < particle.min && !NullableTerm(particle.term))
            {
                // Shorter earlier iterations might have fed more
                if (count >= 1)
                    this.unsure = true;
                // minOccurs unsatisfied and no vacuous iterations possible
                return -1;
            }
            return pos;
        }
    }

    private static readonly XsdBigMatch Instance = new XsdBigMatch();

    private XsdBigMatch()
    {}

    /// <summary>
    /// Run the static pre-scan (Scan) on a content model. A model too
    /// deeply nested for XsdModelLimits is declined instead of raising
    /// the error.
    /// </summary>
    private static bool BigDeterministic(XsdSchema schema, XsdParticle particle)
    {
        try
        {
            return new Scan(schema).Run(particle);
        }
        catch (XsdUnsupportedException)
        {
            // Nested too deeply to prove anything: decline
            return false;
        }
    }

    /// <summary>go-xslt <code>bigNullableTerm</code>.</summary>
    internal static bool NullableTerm(IXsdTerm term)
    {
        return XsdUpa.UpaNullable(new XsdParticle(1, 1, term));
    }

    /// <summary>
    /// go-xslt <code>firstAcceptsTerm</code>: whether an iteration of a term can
    /// start by consuming an element with the given name.
    /// </summary>
    internal static bool FirstAcceptsTerm(XsdSchema schema, IXsdTerm term, XsdName name, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (term is XsdElementDecl decl)
            return schema.MatchesElementName(decl, name);
        if (term is XsdWildcard wc)
            return wc.Matches(name);
        if (term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (mg.compositor == XsdCompositor.Choice)
            {
                foreach (var branch in mg.particles)
                    if (branch.max != 0 && FirstAcceptsTerm(schema, branch.term, name, depth + 1))
                        return true;
                return false;
            }
            // Sequence: the nullable prefix
            foreach (var sub in mg.particles)
            {
                if (sub.max == 0)
                    continue;
                if (FirstAcceptsTerm(schema, sub.term, name, depth + 1))
                    return true;
                if (!XsdUpa.UpaNullable(sub))
                    return false;
            }
            return false;
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>countMatch</code>. It never returns a guessed verdict:
    /// <code>decided == false</code> means "use another engine or give no
    /// verdict". A match is always trustworthy (the greedy run found a witness
    /// parse). A mismatch is trustworthy only when no counter-splitting ambiguity
    /// was met on the way: UPA cannot forbid a position competing with itself
    /// across loop iterations, so whenever an iteration was cut at maxOccurs with
    /// the next child still acceptable, or a repeat failed its minOccurs after
    /// consuming something, a different iteration allocation might have succeeded
    /// and the run reports undecided.
    /// </summary>
    internal static XsdMatchResult CountMatch(XsdSchema schema, XsdParticle particle, List<IXdmNode> kids)
    {
        if (!BigDeterministic(schema, particle))
            return new XsdMatchResult(false, false);
        Run run = new Run(schema, kids);
        int pos = run.Particle(particle, 0);
        bool matched = pos >= 0 && pos == kids.Count;
        if (!matched && run.IsUnsure)
            return new XsdMatchResult(false, false);
        return new XsdMatchResult(matched, true);
    }

    /// <summary>
    /// go-xslt <code>particleDeterministic</code>: the pre-scan memoised on the
    /// particle (its answer depends only on the particle tree and the substitution
    /// groups, both immutable after compile; memoised in
    /// XsdParticle.m_aDet).
    /// </summary>
    internal static bool ParticleDeterministic(XsdSchema schema, XsdParticle particle)
    {
        switch (particle.det.Get())
        {
            case 1:
                return true;
            case 2:
                return false;
            default:
                break;
        }
        bool deterministic = BigDeterministic(schema, particle);
        particle.det.Set(deterministic ? 1 : 2);
        return deterministic;
    }
}
