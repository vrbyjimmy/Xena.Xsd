// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd;

/// <summary>
/// Particle Valid (Restriction), XSD 1.0 section 3.9.6 (cos-particle-restrict),
/// with the XSD 1.1 language-inclusion reading of Content Type Restricts (1.1
/// section 3.4.6.4) as additional acceptance routes (go-xslt
/// <code>restriction.go</code>). When a complex type derives another
/// by restriction, the derived content model must be a valid restriction of the
/// base's: an order and structure preserving mapping where each derived particle
/// restricts a corresponding base particle and every unmapped base particle is
/// emptiable.
/// 
/// .particleRestrictsOK reports whether a derived particle is a valid
/// restriction of a base particle. Where a case is genuinely undecidable with
/// the information modelled (unresolved types, exotic wildcard namespace
/// algebra) it errs toward "valid", so it never rejects a schema it cannot prove
/// invalid. The checker carries the schema through the recursion so element
/// comparisons can consult substitution groups and their blocking rules.
/// 
/// </summary>
sealed class XsdRestrictionChecker
{
    /// <summary>Element count range of a particle; <code>max</code> is -1 if unbounded.</summary>
    private sealed record Bounds(long Min, long Max)
    {}

    /// <summary>Summed occurrences of derived particles mapped onto one base particle.</summary>
    private sealed class Acc
    {
        internal long lo;
        internal long hi;
        internal bool unbounded;
    }

    private readonly XsdSchema schema;
    /// <summary>
    /// The comparison sits inside a MapAndSum mapping (sequence restricting a
    /// choice): XSD 1.0 grants no substitution-group equivalence there
    /// (particlesZ028 is invalid in 1.0, valid in 1.1).
    /// </summary>
    private bool inMapAndSum;
    private int depth;

    /// <summary>Create a checker for comparisons outside a MapAndSum mapping.</summary>
    internal XsdRestrictionChecker(XsdSchema schema)
        : this(schema, false)
    {
    }

    internal XsdRestrictionChecker(XsdSchema schema, bool inMapAndSum)
    {
        this.schema = schema;
        this.inMapAndSum = inMapAndSum;
    }

    internal XsdSchema Schema => this.schema;

    internal bool IsInMapAndSum => this.inMapAndSum;

    private bool Is11()
    {
        return this.schema.version == XsdVersion.V11;
    }

    /// <summary>
    /// go-xslt <code>normalizeParticle</code>: collapse "pointless" particles. A
    /// model group occurring exactly once with a single child particle is
    /// equivalent to that child (this is how a group reference wrapping one element
    /// compares as the element itself).
    /// </summary>
    private static XsdParticle? NormalizeParticle(XsdParticle? particle)
    {
        XsdParticle? cur = particle;
        for (int n = 0; cur != null && cur.min == 1 && cur.max == 1; n++)
        {
            XsdModelLimits.CheckDepth(n);
            if (!(cur.term is XsdModelGroup mg) || mg.particles.Count != 1)
                return cur;
            cur = mg.particles[0];
        }
        return cur;
    }

    /// <summary>
    /// go-xslt <code>flattenSeq</code>: splice a pointless sequence wrapper into
    /// its parent (XSD 1.0 section 3.9.6, cos-particle-restrict clause 2.2). This
    /// is exactly the shape xs:complexContent/xs:extension produces:
    /// sequence(BASE-CONTENT, EXTENSION-CONTENT) where BASE-CONTENT is itself a
    /// 1..1 sequence. A derived
    /// type that restricts such an extension writes the same content flat.
    /// Language preserving by construction, so using it only as an extra acceptance
    /// route cannot approve a model the clause tables would reject for any other
    /// reason.
    /// </summary>
    private static XsdParticle? FlattenSeq(XsdParticle? particle)
    {
        XsdParticle? cur = particle;
        for (int n = 0; cur != null; n++)
        {
            XsdModelLimits.CheckDepth(n);
            if (!(cur.term is XsdModelGroup mg) || mg.compositor != XsdCompositor.Sequence)
                return cur;
            List<XsdParticle> @out = new();
            bool changed = false;
            foreach (var child in mg.particles)
            {
                if (child != null &&
                    child.min == 1 &&
                    child.max == 1 &&
                    child.term is XsdModelGroup childMG &&
                    childMG.compositor == XsdCompositor.Sequence)
                {
                    @out.AddRange(childMG.particles);
                    changed = true;
                }
                else
                    @out.Add(child!);
            }
            if (!changed)
                return cur;
            XsdModelGroup newMG = mg.ShallowCopy;
            newMG.particles = @out;
            // Repeat: splicing may expose a further nested 1..1 sequence
            cur = new XsdParticle(cur.min, cur.max, newMG);
        }
        return null;
    }

    /// <summary>go-xslt <code>occursOK</code>: R's occurrence range is within B's.</summary>
    private static bool OccursOK(XsdParticle r, XsdParticle b)
    {
        if (r.min < b.min)
            return false;
        if (b.max == XsdConstants.Unbounded)
            return true;
        if (r.max == XsdConstants.Unbounded)
            return false;
        return r.max <= b.max;
    }

    /// <summary>
    /// go-xslt <code>sumOccursOK</code>: the MapAndSum occurrence-sum step. The
    /// derived sequence's total range (occurs multiplied by its particle count)
    /// must be within the base choice particle's range. The factor is the number of
    /// particles (section 3.9.6 MapAndSum 2), verified against particlesV001-V020.
    /// </summary>
    private static bool SumOccursOK(XsdParticle r, XsdModelGroup rmg, XsdParticle b)
    {
        long count = rmg.particles.Count;
        if (XsdModelLimits.Mul(r.min, count) < b.min)
            return false;
        if (b.max == XsdConstants.Unbounded)
            return true;
        if (r.max == XsdConstants.Unbounded)
            return false;
        return XsdModelLimits.Mul(r.max, count) <= b.max;
    }

    private static bool Emptiable(XsdParticle? particle)
    {
        return XsdUpa.UpaNullable(particle);
    }

    /// <summary>
    /// Recursive worker of .matchesOnlyEmpty(XsdParticle):
    /// <code>null</code> and a particle with <code>maxOccurs=0</code> match only
    /// empty, an element or wildcard particle does not, and a model group does
    /// if every member particle does (an empty group therefore does).
    /// </summary>
    private static bool MatchesOnlyEmptyImpl(XsdParticle? particle, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null || particle.max == 0)
            return true;
        // An element or wildcard contributes content
        if (!(particle.term is XsdModelGroup mg))
            return false;
        XsdModelLimits.CheckDepth(depth);
        foreach (var sub in mg.particles)
            if (!MatchesOnlyEmptyImpl(sub, depth + 1))
                return false;
        return true;
    }

    /// <summary>
    /// go-xslt <code>matchesOnlyEmpty</code>: whether a particle can match nothing
    /// but the empty sequence, i.e. contributes no element content at all. An empty
    /// model group (an empty sequence) qualifies; any element or wildcard that can
    /// occur does not.
    /// </summary>
    internal static bool MatchesOnlyEmpty(XsdParticle? particle)
    {
        return MatchesOnlyEmptyImpl(particle, 0);
    }

    /// <summary>
    /// The range of the number of child elements a particle can match, the
    /// element-count basis of NSRecurseCheckCardinality. An element or wildcard
    /// particle contributes its own occurrence range. For a model group the
    /// range of one occurrence is computed first - for a choice the smallest
    /// minimum and the largest maximum of its members, for a sequence or all
    /// the sums of its members' ranges - and then multiplied by the particle's
    /// occurrence range. Additions and multiplications saturate (see
    /// XsdModelLimits).
    /// </summary>
    private static Bounds ElementBounds(XsdParticle particle, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // An element or wildcard contributes min..max elements
        if (!(particle.term is XsdModelGroup mg))
            return new Bounds(particle.min, particle.max);
        XsdModelLimits.CheckDepth(depth);
        long childMin = 0;
        long childMax = 0;
        if (mg.compositor == XsdCompositor.Choice)
        {
            childMin = -1;
            foreach (var sub in mg.particles)
            {
                Bounds subBounds = ElementBounds(sub, depth + 1);
                if (childMin < 0 || subBounds.Min < childMin)
                    childMin = subBounds.Min;
                if (subBounds.Max == XsdConstants.Unbounded)
                    childMax = XsdConstants.Unbounded;
                else
                    if (childMax != XsdConstants.Unbounded && subBounds.Max > childMax)
                        childMax = subBounds.Max;
            }
            if (childMin < 0)
                childMin = 0;
        }
        else
        {
            // Sequence or all
            foreach (var sub in mg.particles)
            {
                Bounds subBounds = ElementBounds(sub, depth + 1);
                childMin = XsdModelLimits.Add(childMin, subBounds.Min);
                if (subBounds.Max == XsdConstants.Unbounded || childMax == XsdConstants.Unbounded)
                    childMax = XsdConstants.Unbounded;
                else
                    childMax = XsdModelLimits.Add(childMax, subBounds.Max);
            }
        }
        long min = XsdModelLimits.Mul(childMin, particle.min);
        long max = particle.max == XsdConstants.Unbounded || childMax == XsdConstants.Unbounded ? XsdConstants.Unbounded
            : XsdModelLimits.Mul(childMax, particle.max);
        return new Bounds(min, max);
    }

    /// <summary>
    /// go-xslt <code>nsSubset</code>: whether wildcard a's namespace constraint is
    /// a subset of b's (Wildcard Subset, XSD 1.0 section 3.10.6, XSD 1.1 section
    /// 3.10.6.2), unions included. Whether a wildcard admits a namespace depends
    /// only on which of the namespaces named by the two wildcards it is, so these,
    /// the absent namespace and one that neither names decide.
    /// </summary>
    internal static bool NsSubset(XsdWildcard a, XsdWildcard b, XsdVersion version)
    {
        if (version == XsdVersion.V10 &&
            XsdWildcard.NsOther.Equals(a.nsMode) &&
            XsdWildcard.NsOther.Equals(b.nsMode) &&
            a.parts.Count == 0 &&
            b.parts.Count == 0)
            return a.targetNS.Equals(b.targetNS);
        HashSet<string> named = new();
        a.CollectNamedNamespaces(named);
        b.CollectNamedNamespaces(named);
        named.Add("");
        foreach (var ns in named)
            if (a.AdmitsNamespace(ns) && !b.AdmitsNamespace(ns))
                return false;
        return !a.AdmitsUnnamedNamespace() || b.AdmitsUnnamedNamespace();
    }

    /// <summary>
    /// Recursive worker of XsdWildcard).
    /// An element leaf must have a name the base wildcard admits. A wildcard leaf
    /// must have a namespace constraint that is a subset of the base's
    /// (.nsSubset), a processContents at least as strong, and keep the
    /// base's notQName exclusions. A model group is checked member by member; a
    /// group seen before during this walk is not checked again.
    /// </summary>
    private bool LeavesMatchWildcard(XsdParticle? particle, XsdWildcard wc, HashSet<XsdModelGroup> seen, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null)
            return true;
        if (particle.term is XsdElementDecl decl)
            return wc.Matches(decl.name);
        if (particle.term is XsdWildcard leaf)
        {
            // A restricting wildcard may neither widen the namespace set nor weaken
            // processContents (wildZ008/009), nor drop the base's notQName
            // exclusions (wild050)
            return NsSubset(leaf, wc, this.schema.version) &&
                XsdWildcard.ProcessRank(leaf.process) >= XsdWildcard.ProcessRank(wc.process) &&
                XsdComponentChecks.WcNameSubsetOK(leaf, wc);
        }
        if (particle.term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (!seen.Add(mg))
                return true;
            foreach (var sub in mg.particles)
                if (!LeavesMatchWildcard(sub, wc, seen, depth + 1))
                    return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>leavesMatchWildcard</code>: whether every element and
    /// wildcard leaf of a particle is admitted by a wildcard.
    /// </summary>
    private bool LeavesMatchWildcard(XsdParticle particle, XsdWildcard wc)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return LeavesMatchWildcard(particle, wc, new(), 0);
    }

    /// <summary>
    /// go-xslt <code>coveredByWildcardUnion</code>: whether a derived wildcard
    /// particle is admitted by the combination of the base's wildcard members. No
    /// single base particle subsumes it then, but the base may still accept
    /// everything it does, e.g. an xs:all carrying one ##local and one
    /// notNamespace="##local" wildcard, restricted to a single ##any wildcard. The
    /// subset test is decided over a finite witness alphabet: wildcard admission
    /// depends only on which of the mentioned namespaces a name's namespace is and
    /// whether the exact QName sits on a notQName list, so every mentioned
    /// namespace plus the absent one plus one fresh namespace, crossed with every
    /// mentioned local name plus one fresh one, covers all equivalence classes
    /// (wild048).
    /// </summary>
    private static bool CoveredByWildcardUnion(XsdParticle rp, List<XsdParticle> bs)
    {
        if (!(rp.term is XsdWildcard rw))
            return false;
        List<XsdWildcard> ws = new();
        foreach (var bp in bs)
            if (bp.term is XsdWildcard w)
                ws.Add(w);
        if (ws.Count < 2)
            return false;
        HashSet<string> nsSet = new();
        nsSet.Add("");
        nsSet.Add("\u0001fresh-ns");
        HashSet<string> localSet = new();
        localSet.Add("\u0001fresh");
        List<XsdWildcard> toCollect = new();
        toCollect.Add(rw);
        toCollect.AddRange(ws);
        while (toCollect.Count != 0)
        {
            XsdWildcard w = toCollect.RemoveLast();
            toCollect.AddRange(w.parts);
            nsSet.UnionWith(w.namespaces);
            if (XsdWildcard.NsOther.Equals(w.nsMode))
                nsSet.Add(w.targetNS);
            nsSet.UnionWith(w.notNS);
            foreach (var name in w.notNames)
            {
                nsSet.Add(name.Space);
                localSet.Add(name.Local);
            }
            foreach (var name in w.notDefNames)
            {
                nsSet.Add(name.Space);
                localSet.Add(name.Local);
            }
        }
        foreach (var ns in nsSet)
            foreach (var local in localSet)
            {
                XsdName name = new XsdName(ns, local);
                if (!rw.Matches(name))
                    continue;
                bool admitted = false;
                foreach (var w in ws)
                    if (w.Matches(name))
                    {
                        admitted = true;
                        break;
                    }
                if (!admitted)
                    return false;
            }
        return true;
    }

    /// <summary>
    /// go-xslt <code>elementRestrictsElement</code>: the NameAndTypeOK clauses
    /// that concern the two element declarations themselves (nillable, blocking,
    /// fixed values, type derivation); name and occurrence are the caller's
    /// business.
    /// </summary>
    internal bool ElementRestrictsElement(XsdElementDecl re, XsdElementDecl bt)
    {    // NameAndTypeOK 2: nillable may only narrow (true to false)
        if (re.nillable && !bt.nillable)
            return false;
        // NameAndTypeOK 5: disallowed substitutions must not shrink
        foreach (var blocked in bt.blocked)
            if (!re.blocked.Contains(blocked))
                return false;
        if (bt.hasFixed)
        {
            // NameAndTypeOK 4: a base fixed value constraint must be preserved with
            // the same value (compared in the value space when possible)
            if (!re.hasFixed)
                return false;
            if (!XsdSimpleTypeValidator.SameFixed(XsdComponentParser.SimpleContentType(bt.type), re.@fixed, re.valueConstraintScope, bt.@fixed, bt.valueConstraintScope, this.schema.version))
                return false;
        }
        // 1.1 NameAndTypeOK also demands the {type table}s be equivalent (bug 12185,
        // cta0043; section 3.4.6.4 clause 4.6): the types compared as components,
        // not by the identity of their objects
        if (Is11() && !XsdComponentChecks.TypeTablesEquivalent(re, bt))
            return false;
        return XsdComponentChecks.TypeRestrictsFromStrict(re.type, bt.type);
    }

    /// <summary>
    /// go-xslt <code>substitutableFor</code>: whether derived element re may stand
    /// in for base element bt through bt's substitution group (transitive,
    /// honouring block and abstract). In XSD 1.0 this equivalence is not granted
    /// inside a MapAndSum mapping (particlesZ028).
    /// </summary>
    private bool SubstitutableFor(XsdElementDecl re, XsdElementDecl bt)
    {
        if (this.inMapAndSum && this.schema.version == XsdVersion.V10)
            return false;
        return this.schema.MatchesElementName(bt, re.name);
    }

    /// <summary>
    /// Recursive worker of
    /// XsdElementDecl). A particle
    /// that is <code>null</code> or has <code>maxOccurs=0</code> passes. An element
    /// leaf with the base element's name passes only in 1.1, and then only if its
    /// type restricts the base element's type; any other element leaf must be
    /// substitutable for the base element (._substitutableFor) with a type
    /// that restricts the base element's type. A wildcard leaf fails. A model
    /// group is checked member by member; a group seen before during this walk is
    /// not checked again.
    /// </summary>
    private bool LeavesSubstitutableFor(XsdParticle? particle, XsdElementDecl bt, HashSet<XsdModelGroup> seen, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null || particle.max == 0)
            return true;
        if (particle.term is XsdElementDecl decl)
        {
            if (decl.name.Equals(bt.name))
            {
                // The base element itself as a leaf: the 1.0 case table holds group:elt
                // forbidden unless the group is the head's substitution expansion
                // (particlesHb011 invalid, elemZ027a valid); 1.1 subsumption admits it
                if (!Is11())
                    return false;
                return XsdComponentChecks.TypeRestrictsFrom(decl.type, bt.type);
            }
            return SubstitutableFor(decl, bt) && XsdComponentChecks.TypeRestrictsFrom(decl.type, bt.type);
        }
        if (particle.term is XsdWildcard)
            return false;
        if (particle.term is XsdModelGroup mg)
        {
            XsdModelLimits.CheckDepth(depth);
            if (!seen.Add(mg))
                return true;
            foreach (var sub in mg.particles)
                if (!LeavesSubstitutableFor(sub, bt, seen, depth + 1))
                    return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>leavesSubstitutableFor</code>: whether every element leaf of
    /// r is the base element itself or substitutable for it (wildcard leaves
    /// disqualify).
    /// </summary>
    private bool LeavesSubstitutableFor(XsdParticle r, XsdElementDecl bt)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return LeavesSubstitutableFor(r, bt, new(), 0);
    }

    /// <summary>
    /// go-xslt <code>choiceRunFits</code>: the end index of the shortest run
    /// bs[bi:end] of base particles such that every branch of the derived choice
    /// restricts the run as a 1..1 sequence, or 0 when no run works.
    /// </summary>
    private int ChoiceRunFits(XsdModelGroup mg, List<XsdParticle> bs, int bi)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        for (int end = bi + 1; end <= bs.Count; end++)
        {
            XsdModelGroup runGroup = new XsdModelGroup(XsdCompositor.Sequence);
            runGroup.particles = new(bs.SubList(bi, end));
            XsdParticle run = new XsdParticle(1, 1, runGroup);
            bool ok = true;
            foreach (var branch in mg.particles)
                if (!ParticleRestrictsOK(branch, run))
                {
                    ok = false;
                    break;
                }
            if (ok)
                return end;
        }
        return 0;
    }

    /// <summary>
    /// go-xslt <code>recurseSeq</code>: an order-preserving one-to-one mapping of
    /// R's particles onto B's, skipping only emptiable base particles.
    /// </summary>
    private bool RecurseSeq(List<XsdParticle> rs, List<XsdParticle> bs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int bi = 0;
        foreach (var rp in rs)
        {
            // A removed particle (maxOccurs=0) contributes nothing
            if (MatchesOnlyEmpty(rp))
                continue;
            bool matched = false;
            while (bi < bs.Count)
            {
                if (ParticleRestrictsOK(rp, bs[bi]))
                {
                    bi++;
                    matched = true;
                    break;
                }
                // 1.1 subsumption: a 1..1 choice may cover a contiguous run of base
                // particles when every branch restricts the run-as-sequence on its own;
                // only one branch materialises, and the members it leaves unused must
                // be emptiable, which the per-branch sequence check enforces
                // (particlesHb008)
                if (Is11() &&
                    rp.term is XsdModelGroup mg &&
                    mg.compositor == XsdCompositor.Choice &&
                    rp.min == 1 &&
                    rp.max == 1)
                {
                    int end = ChoiceRunFits(mg, bs, bi);
                    if (end > bi)
                    {
                        bi = end;
                        matched = true;
                        break;
                    }
                }
                if (!Emptiable(bs[bi]))
                    return false;
                bi++;
            }
            if (!matched)
                return false;
        }
        for (; bi < bs.Count; bi++)
            if (!Emptiable(bs[bi]))
                return false;
        return true;
    }

    /// <summary>
    /// go-xslt <code>recurseSeqLenient</code>: a fallback tried only after the
    /// strict one-to-one mapping fails. It lets a repeatable base particle (e.g. a
    /// wildcard with minOccurs=2 maxOccurs=3) absorb several consecutive derived
    /// particles. Because it runs only when the strict mapping already rejected, it
    /// can only accept more.
    /// </summary>
    private bool RecurseSeqLenient(List<XsdParticle> rs, List<XsdParticle> bs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int ri = 0;
        foreach (var bp in bs)
        {
            if (bp.term is XsdWildcard w)
            {
                // A repeatable base wildcard absorbs the run of derived particles it can
                // match; their summed occurrence range must fit within the wildcard's
                long sumMin = 0;
                long sumMax = 0;
                bool unboundedMax = false;
                while (ri < rs.Count && LeavesMatchWildcard(rs[ri], w))
                {
                    Bounds bounds = ElementBounds(rs[ri], 0);
                    sumMin = XsdModelLimits.Add(sumMin, bounds.Min);
                    if (bounds.Max == XsdConstants.Unbounded)
                        unboundedMax = true;
                    else
                        sumMax = XsdModelLimits.Add(sumMax, bounds.Max);
                    ri++;
                }
                if (sumMin < bp.min)
                    return false;
                if (bp.max != XsdConstants.Unbounded && (unboundedMax || sumMax > bp.max))
                    return false;
                continue;
            }
            if (ri < rs.Count && ParticleRestrictsOK(rs[ri], bp))
                ri++;
            else
                if (!Emptiable(bp))
                    return false;
        }
        return ri == rs.Count;
    }

    /// <summary>
    /// go-xslt <code>recurseChoiceOrdered</code>: every R branch restricts some B
    /// branch, in an order-preserving mapping where each base branch is used at
    /// most once (XSD 1.0 rcase-RecurseLax).
    /// </summary>
    private bool RecurseChoiceOrdered(List<XsdParticle> rs, List<XsdParticle> bs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int bi = 0;
        foreach (var rp in rs)
        {
            // A removed branch just drops that option
            if (MatchesOnlyEmpty(rp))
                continue;
            bool matched = false;
            while (bi < bs.Count)
            {
                if (ParticleRestrictsOK(rp, bs[bi]))
                {
                    matched = true;
                    bi++;
                    break;
                }
                bi++;
            }
            if (!matched)
                return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>recurseChoice</code>: every R branch restricts some B branch
    /// (order independent).
    /// </summary>
    private bool RecurseChoice(List<XsdParticle> rs, List<XsdParticle> bs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var rp in rs)
        {
            // A removed branch (maxOccurs=0) just drops that option
            if (MatchesOnlyEmpty(rp))
                continue;
            bool ok = false;
            foreach (var bp in bs)
                if (ParticleRestrictsOK(rp, bp))
                {
                    ok = true;
                    break;
                }
            if (!ok)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Add the element-count range of a derived particle (see
    /// ._elementBounds) to the sum of the base particle it is mapped
    /// onto, creating the sum on first use, and mark that base particle as used.
    /// </summary>
    private static void Accumulate(Acc[] sums, bool[] used, int target, XsdParticle rp)
    {
        Acc acc = sums[target];
        if (acc == null)
        {
            acc = new Acc();
            sums[target] = acc;
        }
        Bounds bounds = ElementBounds(rp, 0);
        acc.lo = XsdModelLimits.Add(acc.lo, bounds.Min);
        if (bounds.Max == XsdConstants.Unbounded)
            acc.unbounded = true;
        else
            acc.hi = XsdModelLimits.Add(acc.hi, bounds.Max);
        used[target] = true;
    }

    /// <summary>
    /// go-xslt <code>recurseUnordered</code> (all, and sequence against all): each
    /// R particle maps to a distinct B particle; unmapped base particles must be
    /// emptiable.
    /// </summary>
    private bool RecurseUnordered(List<XsdParticle> rs, List<XsdParticle> bs)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool b11 = Is11();
        bool[] used = new bool[bs.Count];
        bool[] reserved = new bool[bs.Count];
        Acc[] sums = new Acc[bs.Count];
        List<XsdWildcard> fanWCs = new();
        foreach (var rp in rs)
        {
            // A removed particle contributes nothing
            if (MatchesOnlyEmpty(rp))
                continue;
            // 1.1 subsumption: every derived wildcard particle a base wildcard
            // subsumes (namespace, notQName and processContents wise) accumulates onto
            // it, exact 1:1 fits included, so the occurrence-sum check at the end
            // sees all contributors (all237/wild050 valid; all235.n hi 3+3>5 and
            // all236.n lo 2+2<5 stay invalid). A derived wildcard can never restrict
            // a base element, so this pre-route skips nothing else.
            if (b11 && rp.term is XsdWildcard rw)
            {
                int target = -1;
                for (int i = 0; i < bs.Count; i++)
                    if (bs[i].term is XsdWildcard bw && LeavesMatchWildcard(rp, bw))
                    {
                        target = i;
                        break;
                    }
                if (target >= 0)
                {
                    Accumulate(sums, used, target, rp);
                    fanWCs.Add(rw);
                    continue;
                }
            }
            bool matched = false;
            for (int i = 0; i < bs.Count; i++)
            {
                if (used[i] || reserved[i])
                    continue;
                if (ParticleRestrictsOK(rp, bs[i]))
                {
                    // A base element or wildcard may be shared with a later particle
                    // (substitution or wildcard fan-in below): its occurrences count
                    // from this one on (1.0 RecurseUnordered 2.1, 1.1 section 3.4.6.4
                    // clause 1: a, a is no restriction of all(a?, b?))
                    if (bs[i].term is XsdModelGroup)
                        used[i] = true;
                    else
                        Accumulate(sums, used, i, rp);
                    matched = true;
                    break;
                }
            }
            if (matched)
                continue;
            // A 1..1 choice member of the derived model: only one branch
            // materialises, so it fits when every branch restricts a distinct
            // still-free base member (all234). The targets are only reserved, not
            // used: the final emptiability check still applies to them, exactly
            // because the unpicked branches leave their members absent.
            if (b11 &&
                rp.term is XsdModelGroup mg &&
                mg.compositor == XsdCompositor.Choice &&
                rp.min == 1 &&
                rp.max == 1)
            {
                bool[] taken = new bool[bs.Count];
                bool allOK = true;
                foreach (var branch in mg.particles)
                {
                    int found = -1;
                    for (int i = 0; i < bs.Count; i++)
                    {
                        if (used[i] || reserved[i] || taken[i])
                            continue;
                        if (ParticleRestrictsOK(branch, bs[i]))
                        {
                            found = i;
                            break;
                        }
                    }
                    if (found < 0)
                    {
                        allOK = false;
                        break;
                    }
                    taken[found] = true;
                }
                if (allOK)
                {
                    for (int i = 0; i < taken.Length; i++)
                        if (taken[i])
                            reserved[i] = true;
                    continue;
                }
            }
            // Substitution fan-in: several derived element members substitutable for
            // the same base element particle map onto it together, their occurrence
            // ranges summed against its range (all221: A1{6,8} and A2{6,8}
            // restricting a{10,20})
            if (rp.term is XsdElementDecl re)
            {
                int target = -1;
                for (int i = 0; i < bs.Count; i++)
                    if (bs[i].term is XsdElementDecl bt &&
                        (re.name.Equals(bt.name) || SubstitutableFor(re, bt)) &&
                        ElementRestrictsElement(re, bt))
                    {
                        target = i;
                        break;
                    }
                if (target >= 0)
                {
                    Acc acc = sums[target];
                    if (acc == null)
                    {
                        acc = new Acc();
                        sums[target] = acc;
                    }
                    acc.lo = XsdModelLimits.Add(acc.lo, rp.min);
                    if (rp.max == XsdConstants.Unbounded)
                        acc.unbounded = true;
                    else
                        acc.hi = XsdModelLimits.Add(acc.hi, rp.max);
                    used[target] = true;
                    continue;
                }
            }
            // Group-shaped stragglers a single base wildcard subsumes fan in the same
            // way (their element-count bounds are group totals)
            if (b11)
            {
                int target = -1;
                for (int i = 0; i < bs.Count; i++)
                    if (bs[i].term is XsdWildcard bw && LeavesMatchWildcard(rp, bw))
                    {
                        target = i;
                        break;
                    }
                if (target >= 0)
                {
                    Accumulate(sums, used, target, rp);
                    continue;
                }
            }
            if (!CoveredByWildcardUnion(rp, bs))
                return false;
        }
        for (int i = 0; i < sums.Length; i++)
        {
            Acc acc = sums[i];
            if (acc == null)
                continue;
            XsdParticle bp = bs[i];
            if (acc.lo < bp.min)
                return false;
            if (bp.max != XsdConstants.Unbounded && (acc.unbounded || acc.hi > bp.max))
                return false;
        }
        for (int i = 0; i < bs.Count; i++)
        {
            XsdParticle bp = bs[i];
            if (!used[i] && !Emptiable(bp))
                return false;
            // 1.1 all-group competition: a removed (emptiable, unused) base element
            // whose name a derived wildcard admits flips the attribution, the base
            // element-assesses that name, the derived wildcard-assesses it, so the
            // derived only restricts the base if the wildcard route is at most as
            // permissive: the name's global declaration type must derive from the
            // removed particle's type; a lax or skip wildcard with no declaration
            // admits anything and cannot restrict it (wild069 invalid versus wild068's
            // sequence twin, where order shields the removed slot)
            if (!used[i] && b11 && bp.term is XsdElementDecl bt)
            {
                foreach (var rw in fanWCs)
                {
                    if (!rw.Matches(bt.name))
                        continue;
                    XsdElementDecl? global = this.schema.elements.Get(bt.name);
                    if (global == null)
                    {
                        // Strict without a declaration rejects the name outright
                        if (XsdWildcard.ProcessStrict.Equals(rw.process))
                            continue;
                        return false;
                    }
                    if (!XsdComponentChecks.TypeRestrictsFrom(global.type, bt.type))
                        return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>mapAndSumMapping</code>: every non-empty derived particle
    /// must be a valid restriction of some base choice branch. (The
    /// occurrence-sum step is enforced separately via ._sumOccursOK.)
    /// </summary>
    private bool MapAndSumMapping(XsdModelGroup r, XsdModelGroup b)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var rp in r.particles)
        {
            if (MatchesOnlyEmpty(rp))
                continue;
            bool ok = false;
            foreach (var bp in b.particles)
                if (ParticleRestrictsOK(rp, bp))
                {
                    ok = true;
                    break;
                }
            if (!ok)
                return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>groupRestrictsGroup</code>: the same-compositor recursions
    /// and sequence against all.
    /// </summary>
    private bool GroupRestrictsGroup(XsdModelGroup r, XsdModelGroup b)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (r.compositor == b.compositor)
        {
            switch (r.compositor)
            {
                case XsdCompositor.Sequence:
                    return RecurseSeq(r.particles, b.particles) ||
                        RecurseSeqLenient(r.particles, b.particles);
                case XsdCompositor.Choice:
                    // rcase-RecurseLax is order preserving in 1.0 (particlesT002/T009);
                    // 1.1 subsumption is order free
                    if (!Is11())
                        return RecurseChoiceOrdered(r.particles, b.particles);
                    return RecurseChoice(r.particles, b.particles);
                case XsdCompositor.All:
                    // rcase-Recurse (all:all) is order preserving in 1.0 too
                    // (particlesS002); 1.1 keeps the unordered mapping (all221 fan-in)
                    if (!Is11())
                        return RecurseSeq(r.particles, b.particles);
                    return RecurseUnordered(r.particles, b.particles);
                default:
                    break;
            }
        }
        if (r.compositor == XsdCompositor.Sequence && b.compositor == XsdCompositor.All)
            return RecurseUnordered(r.particles, b.particles);
        if (r.compositor == XsdCompositor.Sequence && b.compositor == XsdCompositor.Choice)
        {
            bool prev = this.inMapAndSum;
            this.inMapAndSum = true;
            try
            {
                return MapAndSumMapping(r, b);
            }
            finally
            {
                this.inMapAndSum = prev;
            }
        }
        // Every other compositor pairing (choice:seq, all:seq, all:choice,
        // choice:all) is forbidden by the Particle Valid (Restriction) case table
        return false;
    }

    /// <summary>
    /// go-xslt <code>particleRestrictsGroup</code>: a single element or wildcard R
    /// restricting a group B.
    /// </summary>
    private bool ParticleRestrictsGroup(XsdParticle r, XsdModelGroup b)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (b.compositor == XsdCompositor.Choice)
        {
            foreach (var bp in b.particles)
                if (ParticleRestrictsOK(r, bp))
                    return true;
            return false;
        }
        // Sequence or all
        bool matched = false;
        foreach (var bp in b.particles)
        {
            if (!matched && ParticleRestrictsOK(r, bp))
            {
                matched = true;
                continue;
            }
            if (!Emptiable(bp))
                return false;
        }
        return matched;
    }

    /// <summary>
    /// One pass of the restriction check on the particles exactly as given,
    /// without any normalisation; .particleRestrictsOK adds the
    /// normalising retries. By the kind of the base term:
    /// <ul>
    /// <li>no derived particle: valid if the base is absent or emptiable;</li>
    /// <li>no base particle: valid only if the derived particle matches nothing
    /// but the empty sequence;</li>
    /// <li>wildcard base: a derived group must fit with its total element-count
    /// range and have only admitted leaves (NSRecurseCheckCardinality); a derived
    /// element or wildcard must fit with its own occurrence range, be admitted,
    /// and a wildcard must not weaken processContents;</li>
    /// <li>element base: a derived element must fit the occurrence range, satisfy
    /// .elementRestrictsElement and have the same name or be
    /// substitutable for the base element; a derived group passes only if the
    /// base element has no fixed value and no block, its element-count range
    /// fits and every leaf is substitutable (elemZ027a/b); a derived wildcard
    /// fails;</li>
    /// <li>group base: a derived group must fit the occurrence range (for a
    /// sequence restricting a choice the summed range of MapAndSum clause 2)
    /// and restrict the group per compositor, or, in 1.1 against an all or
    /// sequence base, be a non-empty 1..1 choice whose every branch restricts
    /// the base on its own; a derived element or wildcard is tried at 1..1
    /// against the group when the base repeats without bound and the occurrence
    /// ranges fit, else with its own occurrences against a base admitting at
    /// most one iteration (RecurseAsIfGroup).</li>
    /// </ul>
    /// Any other combination is accepted.
    /// </summary>
    private bool ParticleRestrictsOKRaw(XsdParticle? r, XsdParticle? b)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (r == null)
            return b == null || Emptiable(b);
        // Restricting an empty (no-particle) base: the derived particle is valid
        // only if it matches nothing but empty (an empty sequence); an optional
        // element would add content and is invalid
        if (b == null)
            return MatchesOnlyEmpty(r);
        if (b.term is XsdWildcard bt)
        {
            // NSRecurseCheckCardinality: a group restricting a wildcard compares its
            // total element-count range (not the group particle's own occurs) against
            // the wildcard's occurrence range; every leaf must be wildcard-admitted
            if (r.term is XsdModelGroup)
            {
                Bounds bounds = ElementBounds(r, 0);
                if (bounds.Min < b.min)
                    return false;
                if (b.max != XsdConstants.Unbounded &&
                    (bounds.Max == XsdConstants.Unbounded || bounds.Max > b.max))
                    return false;
                return LeavesMatchWildcard(r, bt);
            }
            // Element or wildcard R: occurrences fit and its namespace is admitted. A
            // derived wildcard additionally must not weaken processContents
            // (strict > lax > skip).
            if (r.term is XsdWildcard rw &&
                XsdWildcard.ProcessRank(rw.process) < XsdWildcard.ProcessRank(bt.process))
                return false;
            return OccursOK(r, b) && LeavesMatchWildcard(r, bt);
        }
        if (b.term is XsdElementDecl belem)
        {
            if (!(r.term is XsdElementDecl re))
            {
                // A wildcard cannot restrict an element. A group can when every element
                // leaf is the base element itself or substitutable for it (elemZ027a/b:
                // choice{m1,m2} restricting the head), compared on the element-count
                // basis like NSRecurseCheckCardinality. Value constraints or blocking
                // on the base stay conservative rejects.
                if (r.term is XsdModelGroup && !belem.hasFixed && belem.blocked.Count == 0)
                {
                    Bounds bounds = ElementBounds(r, 0);
                    if (bounds.Min >= b.min &&
                        (b.max == XsdConstants.Unbounded ||
                        (bounds.Max != XsdConstants.Unbounded && bounds.Max <= b.max)) &&
                        LeavesSubstitutableFor(r, belem))
                        return true;
                }
                return false;
            }
            if (!OccursOK(r, b) || !ElementRestrictsElement(re, belem))
                return false;
            if (re.name.Equals(belem.name))
                return true;
            // NameAndTypeOK via substitution: the derived element may be a transitive
            // substitution-group member of the base element that the base permits
            // (abstract members and blocked derivations excluded)
            return SubstitutableFor(re, belem);
        }
        if (b.term is XsdModelGroup bgroup)
        {
            if (r.term is XsdModelGroup rt)
            {
                bool occ = OccursOK(r, b);
                if (rt.compositor == XsdCompositor.Sequence && bgroup.compositor == XsdCompositor.Choice)
                {
                    // MapAndSum clause 2 is the occurrence rule for sequence to choice:
                    // the sequence's summed range (min/max times the particle count) must
                    // fit the base choice's range. It both accepts what the plain range
                    // check rejects (particlesV003) and rejects what it accepts
                    // (particlesV005: (1,2)x2=(2,4) not within (0,2)).
                    occ = SumOccursOK(r, rt, b);
                }
                if (occ && GroupRestrictsGroup(rt, bgroup))
                    return true;
                // XSD 1.1 subsumption, choice over an all or a sequence: L(choice) is
                // the union of its branches, so a 1..1 choice fits if every branch
                // restricts the whole base group on its own (all231/232 valid; all233.n's
                // a{1,8} branch still fails; choice(a,b) restricts seq(a?,b?) by
                // section 3.4.6.4's language inclusion; the route stays out of 1.0,
                // particlesHb009, where the case table forbids choice:seq). Gated on
                // exact 1..1 occurs: a repeating choice concatenates branch picks and
                // cannot be decomposed per branch.
                if (Is11() &&
                    rt.compositor == XsdCompositor.Choice &&
                    (bgroup.compositor == XsdCompositor.All || bgroup.compositor == XsdCompositor.Sequence) &&
                    r.min == 1 &&
                    r.max == 1 &&
                    rt.particles.Count != 0)
                {
                    bool ok = true;
                    foreach (var branch in rt.particles)
                        if (!ParticleRestrictsOK(branch, b))
                        {
                            ok = false;
                            break;
                        }
                    if (ok)
                        return true;
                }
                return false;
            }
            // Element or wildcard R. RecurseAsIfGroup is ambiguous about whether the
            // synthesised wrapper group carries R's occurrence range (with R inside at
            // 1..1) or 1..1 (with R keeping its occurs). The suite grants the
            // permissive reading only when the base group repeats without bound
            // (particlesZ001), and holds the strict one elsewhere
            // (particlesHa161/K006), so the wrapper-carries-occurs route is gated on
            // b.max == unbounded.
            if (b.max == XsdConstants.Unbounded && OccursOK(r, b))
            {
                XsdParticle r1 = new XsdParticle(1, 1, r.term);
                if (ParticleRestrictsGroup(r1, bgroup))
                    return true;
            }
            // Legacy route kept as an additional acceptance path: R with its own
            // occurs against a base group admitting exactly one iteration
            if (b.min > 1 || b.max == 0)
                return false;
            return ParticleRestrictsGroup(r, bgroup);
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>particleRestrictsOK</code>: first tries the particles as they
    /// are; when that rejects, it retries with the derived side's pointless
    /// wrappers collapsed. Normalisation is thus purely an additional acceptance
    /// route (monotone accept-more): it can fix a false rejection (a 1..1 group
    /// reference wrapping one element restricting that element) but can never newly
    /// reject a mapping the raw pass accepted.
    /// </summary>
    internal bool ParticleRestrictsOK(XsdParticle? r, XsdParticle? b)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (this.depth >= XsdModelLimits.MaxDepth)
            throw XsdModelLimits.TooDeep();
        this.depth++;
        try
        {
            if (ParticleRestrictsOKRaw(r, b))
                return true;
            XsdParticle? nr = NormalizeParticle(r);
            if (nr != r && ParticleRestrictsOKRaw(nr, b))
                return true;
            // Base-side collapse is retried only when the base reduces to a wildcard:
            // that routes into the strict NSRecurseCheckCardinality/occurs check
            // (which cannot blanket-accept), fixing e.g. all{e1,e2,e3} restricting
            // seq{any 3..3}. A general base collapse would instead reach lenient group
            // paths and has been shown to accept invalid restrictions.
            XsdParticle? nb = NormalizeParticle(b);
            if (nb != b && nb != null && nb.term is XsdWildcard)
            {
                if (ParticleRestrictsOKRaw(NormalizeParticle(r), nb))
                    return true;
            }
            // Pointless-sequence elimination on both sides, tried as one more
            // accept-more route so a flat restriction of an xs:extension's nested
            // base-content sequence maps particle for particle
            XsdParticle? fr = FlattenSeq(r);
            XsdParticle? fb = FlattenSeq(b);
            if ((fr != r || fb != b) && ParticleRestrictsOKRaw(fr, fb))
                return true;
            // XSD 1.1 subsumption, min-0 lifting: with an emptiable base, L(R{min:0})
            // is {empty} union L(R{min:1}) and the empty sequence is in L(B), so R fits
            // if its min:1 twin does (particlesHa161, addB118; in 1.0 the same pairs
            // stay invalid under the clause tables, Ha162 pins that)
            if (r != null && Is11() && r.min == 0 && Emptiable(b))
            {
                XsdParticle r1 = new XsdParticle(1, r.max, r.term);
                if (ParticleRestrictsOKRaw(r1, b))
                    return true;
                XsdParticle? nr1 = NormalizeParticle(r1);
                if (nr1 != r1 && ParticleRestrictsOKRaw(nr1, b))
                    return true;
            }
            return false;
        }
        finally
        {
            this.depth--;
        }
    }
}
