// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The grammar matcher (go-xslt <code>content.go</code>): does the child
/// element sequence satisfy a content model? The matcher is a pure function of
/// (particle, start position) over a fixed child list, so its results are
/// memoised, which turns the otherwise exponential backtracking over nested and
/// repeating groups into polynomial time. A step budget is a final backstop
/// against pathological models. The effective content model and attribute
/// helpers of go-xslt's <code>content.go</code> live in XsdSchema
/// (<code>effectiveParticle</code>, <code>effectiveAttrs</code>,
/// <code>effectiveOpenContent</code>, <code>matchesElementName</code>,
/// <code>substitutionAllowed</code>, <code>contentDecls</code>) and
/// XsdWildcard (<code>wildcardMatches</code>,
/// <code>wildcardAdmits</code>).
/// </summary>
sealed class XsdContentMatcher
{
    /// <summary>Above this many children the linear counting matcher takes over.</summary>
    private const int MaxNfaChildren = 600;
    private const int StepBudget = 120_000;
    /// <summary>
    /// The most child positions one matching run, or all trial parses of one attribution together, visit: the limit of
    /// large instances with open content.
    /// </summary>
    private const long WorkBudget = 100_000_000;

    /// <summary>
    /// The memo key of Matcher.particle: a particle (by identity of the
    /// record component, as particles do not override <code>equals</code>) and a
    /// start position.
    /// </summary>
    private sealed record MKey(XsdParticle Particle, int Start)
    {}

    /// <summary>
    /// Recursive worker of .allMembers(XsdModelGroup): append the member
    /// particles of an xs:all to <code>aOut</code>, replacing every 1..1 particle
    /// whose term is another xs:all by that group's members. A group already on
    /// the current path is skipped.
    /// </summary>
    private static bool AllMembersRecursive(XsdModelGroup mg, HashSet<XsdModelGroup> seen, List<XsdParticle> @out, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > XsdModelLimits.MaxDepth)
            return false;
        // Cyclic group reference: stop rather than recurse forever
        if (!seen.Add(mg))
            return true;
        try
        {
            foreach (var sub in mg.particles)
            {
                if (sub.term is XsdModelGroup inner &&
                    inner.compositor == XsdCompositor.All &&
                    sub.min == 1 &&
                    sub.max == 1)
                {
                    if (!AllMembersRecursive(inner, seen, @out, depth + 1))
                        return false;
                }
                else
                    @out.Add(sub);
            }
            return true;
        }
        finally
        {
            seen.Remove(mg);
        }
    }

    /// <summary>
    /// Flatten the member particles of an xs:all: a 1..1 reference to a named
    /// group holding another xs:all contributes that group's members directly
    /// (XSD 1.1 allows such a reference; the wrapper particle carries no
    /// occurrence of its own). Shared by the matcher and the automata of
    /// XsdExplain.
    /// </summary>
    internal static List<XsdParticle>? AllMembers(XsdModelGroup mg)
    {
        List<XsdParticle> ret = new();
        return AllMembersRecursive(mg, new(), ret, 0) ? ret : null;
    }

    /// <summary>
    /// One matching run over a fixed child list. The result sets of its methods
    /// are memoised and shared: they must not be modified.
    /// </summary>
    private sealed class Matcher
    {
        private readonly XsdSchema schema;
        private readonly XsdName[] names;
        private Dictionary<MKey, BitSet> memo = new();
        /// <summary>Recursion stack, to break cyclic group references.</summary>
        private readonly HashSet<MKey> active = new();
        private int budget = StepBudget;
        private long work;
        private int depth;
        /// <summary>Budget (or depth) ran out: the verdict is undetermined.</summary>
        private bool exhausted;
        /// <summary>
        /// When set, an interleave open-content wildcard (1.1): at any position,
        /// children it admits may be skipped over.
        /// </summary>
        private readonly XsdWildcard? open;
        /// <summary>
        /// Pin an attribution per child index during the greedy left-to-right
        /// assignment (see XsdContentMatcher.greedyOpenAttribution).
        /// </summary>
        private readonly BitSet forceOpen;
        private readonly BitSet forceModel;
        /// <summary>
        /// The child index pinned to one element declaration (see
        /// XsdContentMatcher.attributedDecl), -1 for none: only a particle
        /// of that declaration may take the child, no wildcard and no other
        /// declaration.
        /// </summary>
        private int pinIndex = -1;
        private XsdElementDecl? pinDecl;

        internal Matcher(XsdSchema schema, XsdName[] names, XsdWildcard? open, BitSet forceOpen, BitSet forceModel, long work = WorkBudget)
        {
            this.work = work;
            this.schema = schema;
            this.names = names;
            this.open = open;
            this.forceOpen = forceOpen;
            this.forceModel = forceModel;
        }

        /// <summary>
        /// Pin a child to the particles of one element declaration. The caller
        /// also pins the child to the model (no open content skips it).
        /// </summary>
        internal void Pin(int index, XsdElementDecl decl)
        {
            this.pinIndex = index;
            this.pinDecl = decl;
        }

        private bool IsPinAllowed(IXsdTerm term, int pos)
        {
            return pos != this.pinIndex || term == this.pinDecl;
        }

        internal bool IsExhausted => this.exhausted;

        /// <summary>What is left of the work budget.</summary>
        internal long Work => this.work;


        /// <summary>
        /// The position and those reached from it by skipping children the
        /// interleave open content admits.
        /// </summary>
        private BitSet Clo(int pos)
        {
            BitSet ret = new BitSet();
            ret.Set(pos);
            return CloSet(ret);
        }

        /// <summary>
        /// ._clo(int) applied to every position of a set. A run of skipped children
        /// covers the closure of each position in it, so the children are passed
        /// once whatever the size of the set.
        /// </summary>
        internal BitSet CloSet(BitSet positions)
        {
            if (this.open == null)
                return positions;
            BitSet ret = new BitSet();
            for (int p = positions.NextSetBit(0); p >= 0; p = positions.NextSetBit(p + 1))
            {
                ret.Set(p);
                while (p < this.names.Length && !this.forceModel.Get(p) && this.open.Matches(this.names[p]))
                {
                    p++;
                    ret.Set(p);
                    this.work--;
                }
            }
            return ret;
        }
        private bool PartNullable(XsdParticle particle, HashSet<XsdModelGroup> seen, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (particle.min == 0)
                return true;
            if (particle.term is XsdModelGroup mg)
                return GroupNullable(mg, seen, depth);
            return false;
        }

        /// <summary>
        /// Whether a model group can match zero children: a choice if any member
        /// particle is nullable (an empty choice therefore is not), a sequence or
        /// all if every member particle is. A group already on the current path (a
        /// cyclic group reference) counts as not nullable. Beyond
        /// XsdModelLimits.MAX_DEPTH the run is marked exhausted and
        /// <code>false</code> is returned.
        /// </summary>
        private bool GroupNullable(XsdModelGroup mg, HashSet<XsdModelGroup> seen, int depth)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (depth > XsdModelLimits.MaxDepth)
            {
                this.exhausted = true;
                return false;
            }
            // Cyclic group references are non-nullable, to break the recursion
            if (!seen.Add(mg))
                return false;
            try
            {
                if (mg.compositor == XsdCompositor.Choice)
                {
                    foreach (var sub in mg.particles)
                        if (PartNullable(sub, seen, depth + 1))
                            return true;
                    // An empty choice matches nothing, not even the empty sequence, so a
                    // required empty choice is unsatisfiable (complex022)
                    return false;
                }
                // Sequence or all
                foreach (var sub in mg.particles)
                    if (!PartNullable(sub, seen, depth + 1))
                        return false;
                return true;
            }
            finally
            {
                seen.Remove(mg);
            }
        }

        private bool Nullable(IXsdTerm term)
        {
            if (term is XsdModelGroup mg)
                return GroupNullable(mg, new(), 0);
            return false;
        }

        /// <summary>
        /// The member particles of an xs:all (.allMembers); beyond
        /// XsdModelLimits.MAX_DEPTH the run is marked exhausted and the
        /// group has no members.
        /// </summary>
        private List<XsdParticle> AllMembersImpl(XsdModelGroup mg)
        {
            List<XsdParticle>? ret = AllMembers(mg);
            if (ret != null)
                return ret;
            this.exhausted = true;
            return new();
        }

        private int AllPick(List<XsdParticle> members, int[] counts, XsdName name, int pos)
        {
            for (int i = 0; i < members.Count; i++)
            {
                XsdParticle sub = members[i];
                if (sub.term is XsdElementDecl decl &&
                    Room(sub, counts[i]) &&
                    this.schema.MatchesElementName(decl, name) &&
                    IsPinAllowed(decl, pos))
                    return i;
            }
            for (int i = 0; i < members.Count; i++)
            {
                XsdParticle sub = members[i];
                if (sub.term is XsdWildcard wc &&
                    Room(sub, counts[i]) &&
                    wc.Matches(name) &&
                    IsPinAllowed(wc, pos))
                    return i;
            }
            return -1;
        }

        private static bool Room(XsdParticle member, int count)
        {
            return member.max == XsdConstants.Unbounded || count < member.max;
        }

        /// <summary>
        /// Match an xs:all group: each member may appear in any order, up to its own
        /// occurrence limits (1.0 caps every member at 0..1; 1.1 allows any bounds,
        /// wildcard members, and a group reference to another xs:all). Members are
        /// distinguished by name, so a greedy assignment, most specific member
        /// first, is enough.
        /// </summary>
        private BitSet AllImpl(XsdModelGroup mg, int pos)
        {
            List<XsdParticle> members = AllMembersImpl(mg);
            int[] counts = new int[members.Count];
            int cur = pos;
            while (cur < this.names.Length)
            {
                this.work--;
                int picked = AllPick(members, counts, this.names[cur], cur);
                if (picked < 0)
                {
                    // Interleave open content admits extra children between the members
                    // of the all group (open008)
                    if (this.open != null && this.open.Matches(this.names[cur]))
                    {
                        cur++;
                        continue;
                    }
                    break;
                }
                counts[picked]++;
                cur++;
            }
            for (int i = 0; i < members.Count; i++)
                if (counts[i] < members[i].min)
                    return new BitSet();
            BitSet ret = new BitSet();
            ret.Set(cur);
            return ret;
        }

        /// <summary>
        /// The end positions of one occurrence of a model group started at a
        /// position: for a choice the union over its member particles, for an
        /// xs:all the result of ._all, and for a sequence the member
        /// particles applied one after the other to the whole set of positions
        /// reached so far (stopping early with the empty set when no position
        /// remains).
        /// </summary>
        private BitSet Group(XsdModelGroup mg, int pos)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (mg.compositor)
            {
                case XsdCompositor.Choice:
                {
                    BitSet @out = new BitSet();
                    foreach (var sub in mg.particles)
                        @out.Or(Particle(sub, pos));
                    return @out;
                }
                case XsdCompositor.All:
                    return AllImpl(mg, pos);
                default:
                {
                    BitSet cur = new BitSet();
                    cur.Set(pos);
                    foreach (var sub in mg.particles)
                    {
                        BitSet next = new BitSet();
                        for (int p = cur.NextSetBit(0); p >= 0; p = cur.NextSetBit(p + 1))
                            next.Or(Particle(sub, p));
                        if (next.IsEmpty)
                            return next;
                        cur = next;
                    }
                    return cur;
                }
            }
        }

        /// <summary>
        /// The end positions of exactly one occurrence of a term at a position. An
        /// element declaration consumes the child at that position when its name is
        /// governed by the declaration (directly or through the substitution group)
        /// and the child is not pinned to the open content; a wildcard does the same
        /// for a name it allows. A model group is delegated to ._group.
        /// </summary>
        private BitSet TermOnce(IXsdTerm term, int pos)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (term is XsdElementDecl decl)
            {
                if (pos < this.names.Length &&
                    !this.forceOpen.Get(pos) &&
                    IsPinAllowed(decl, pos) &&
                    this.schema.MatchesElementName(decl, this.names[pos]))
                {
                    BitSet ret = new BitSet();
                    ret.Set(pos + 1);
                    return ret;
                }
            }
            else
                if (term is XsdWildcard wc)
                {
                    if (pos < this.names.Length && !this.forceOpen.Get(pos) && IsPinAllowed(wc, pos) && wc.Matches(this.names[pos]))
                    {
                        BitSet ret = new BitSet();
                        ret.Set(pos + 1);
                        return ret;
                    }
                }
                else
                    if (term is XsdModelGroup mg)
                        return Group(mg, pos);
            return new BitSet();
        }


        internal BitSet Particle(XsdParticle particle, int start)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            MKey key = new MKey(particle, start);
            BitSet? memo = this.memo.GetValueOrDefault(key);
            if (memo != null)
                return memo;
            // A cyclic (invalid) group reference: treat as no match
            if (this.active.Contains(key))
                return new BitSet();
            if (this.budget <= 0 || this.work <= 0 || this.depth >= XsdModelLimits.MaxDepth)
            {
                this.exhausted = true;
                return new BitSet();
            }
            this.active.Add(key);
            this.budget--;
            this.depth++;
            try
            {
                // A nullable term (an xs:all or group whose members are all optional)
                // can satisfy an occurrence with zero width, so the minimum required
                // occurrences can be padded with empty matches. Such a particle
                // therefore behaves like min=0 for the reachable end positions.
                bool termNull = Nullable(particle.term);
                // The particles of a sequence or choice skip open content before their
                // first child themselves: starting the group at the first position of a
                // run is enough. The greedy xs:all may end elsewhere from a later start.
                bool skipsItself = particle.term is XsdModelGroup group && group.compositor != XsdCompositor.All;
                BitSet closure = Clo(start);
                BitSet ends = new BitSet();
                if (particle.min == 0 || termNull)
                    ends.Or(closure);
                BitSet positions = new BitSet();
                if (skipsItself)
                    positions.Set(start);
                else
                    positions.Or(closure);
                for (int reps = 1;; reps++)
                {
                    if (particle.max != XsdConstants.Unbounded && reps > particle.max)
                        break;
                    // Only advancing matches count, so this bounds the repetition
                    if (reps > names.Length + 1)
                        break;
                    // The sets are as long as the children, whatever is in them
                    this.work -= this.names.Length / 512;
                    BitSet next = new BitSet();
                    for (int pos = positions.NextSetBit(0); pos >= 0; pos = positions.NextSetBit(pos + 1))
                    {
                        if (--this.work <= 0)
                        {
                            this.exhausted = true;
                            return new BitSet();
                        }
                        BitSet once = TermOnce(particle.term, pos);
                        for (int e = once.NextSetBit(0); e >= 0; e = once.NextSetBit(e + 1))
                        {
                            this.work--;
                            if (e > pos)
                                next.Set(e);
                        }
                    }
                    closure = CloSet(next);
                    // The caller must not see its own set changed
                    positions = skipsItself || this.open == null ? next : closure.Clone();
                    if (reps >= particle.min || termNull)
                    {
                        // A position reached by fewer occurrences that suffice has been
                        // continued already, with at least as many occurrences left
                        positions.AndNot(ends);
                        ends.Or(closure);
                    }
                    if (positions.IsEmpty)
                        break;
                }
                this.memo[key] = ends;
                return ends;
            }
            finally
            {
                this.depth--;
                this.active.Remove(key);
            }
        }
    }

    private static readonly XsdContentMatcher Instance = new XsdContentMatcher();

    private XsdContentMatcher()
    {}


    internal static XsdName[] NamesOf(List<IXdmNode> kids)
    {
        XsdName[] ret = new XsdName[kids.Count];
        for (int i = 0; i < ret.Length; i++)
            ret[i] = XsdName.Of(kids[i].Name!);
        return ret;
    }

    /// <summary>
    /// go-xslt <code>contentMatches</code>: whether the children satisfy the
    /// particle. <code>decided</code> is false when the matcher's step budget (or
    /// depth bound) was exhausted, meaning the verdict is undetermined rather than
    /// "does not match".
    /// </summary>
    internal static XsdMatchResult ContentMatches(XsdSchema schema, XsdParticle? particle, List<IXdmNode> kids)
    {
        if (particle == null)
            return new XsdMatchResult(kids.Count == 0, true);
        // The matching cost of the position-set matcher scales ~O(P*N^2), so very
        // large instances go to the linear counting matcher instead: it decides
        // every name-deterministic model and returns no verdict for the rest
        if (kids.Count > MaxNfaChildren)
            return XsdBigMatch.CountMatch(schema, particle, kids);
        // A name-deterministic model goes to the linear counting matcher first.
        // Only its positive verdict is taken (that is a witness parse, so the exact
        // matcher below would agree), while a negative one still runs the exact
        // matcher. It allocates several sets per particle per element; for the
        // common valid, deterministic case this skips all of it.
        if (XsdBigMatch.ParticleDeterministic(schema, particle))
        {
            XsdBigMatch.Run run = new XsdBigMatch.Run(schema, kids);
            int pos = run.Particle(particle, 0);
            if (pos >= 0 && pos == kids.Count)
                return new XsdMatchResult(true, true);
        }
        Matcher matcher = new Matcher(schema, NamesOf(kids), null, new BitSet(), new BitSet());
        bool matched = matcher.Particle(particle, 0).Get(kids.Count);
        return new XsdMatchResult(matched, !matcher.IsExhausted);
    }

    /// <summary>
    /// The work of .contentMatchesOpen with a pinned child: interleave
    /// lets wildcard-admitted children appear anywhere (position closure), suffix
    /// only after a complete match of the model.
    /// </summary>
    private static XsdMatchResult MatchOpen(XsdSchema schema, XsdParticle? particle, XsdName[] names, XsdOpenContent? openContent, int pinIndex, XsdElementDecl? pinDecl)
    {
        XsdWildcard? wc = openContent == null ? null : openContent.wildcard;
        BitSet forceModel = new BitSet();
        if (pinIndex >= 0)
            forceModel.Set(pinIndex);
        Matcher matcher = new Matcher(schema, names, wc != null && XsdOpenContent.ModeInterleave.Equals(openContent!.mode) ? wc
            : null, new BitSet(), forceModel);
        if (pinIndex >= 0)
            matcher.Pin(pinIndex, pinDecl!);
        BitSet ends;
        if (particle == null)
        {
            BitSet start = new BitSet();
            start.Set(0);
            ends = matcher.CloSet(start);
        }
        else
            ends = matcher.Particle(particle, 0);
        if (ends.Get(names.Length))
            return new XsdMatchResult(true, !matcher.IsExhausted);
        if (wc != null && XsdOpenContent.ModeSuffix.Equals(openContent!.mode))
        {
            for (int end = ends.NextSetBit(0); end >= 0; end = ends.NextSetBit(end + 1))
            {
                bool all = true;
                for (int i = end; i < names.Length; i++)
                    if (i == pinIndex || !wc.Matches(names[i]))
                    {
                        all = false;
                        break;
                    }
                if (all)
                    return new XsdMatchResult(true, !matcher.IsExhausted);
            }
        }
        return new XsdMatchResult(false, !matcher.IsExhausted);
    }

    /// <summary>
    /// go-xslt <code>contentMatchesOpen</code>: .contentMatches with XSD
    /// 1.1 open content. Interleave lets wildcard-admitted children appear
    /// anywhere (position closure), suffix only after a complete match of the
    /// model.
    /// </summary>
    internal static XsdMatchResult ContentMatchesOpen(XsdSchema schema, XsdParticle? particle, List<IXdmNode> kids, XsdOpenContent? openContent)
    {
        if (openContent == null || openContent.wildcard == null)
            return ContentMatches(schema, particle, kids);
        return MatchOpen(schema, particle, NamesOf(kids), openContent, -1, null);
    }

    /// <summary>
    /// One trial parse of .greedyOpenAttribution: whether the whole child
    /// list matches the model with the interleave wildcard and the given pins.
    /// </summary>
    private static bool TryImpl(XsdSchema schema, XsdParticle particle, XsdName[] names, XsdWildcard open, BitSet forceOpen, BitSet forceModel, ref long work)
    {
        Matcher matcher = new Matcher(schema, names, open, forceOpen, forceModel, work);
        bool matched = matcher.Particle(particle, 0).Get(names.Length);
        work = matcher.Work;
        if (matcher.IsExhausted)
            throw new XsdUnsupportedException("pathological content model - no verdict");
        return matched;
    }

    /// <summary>
    /// The names of the children that some element declaration or wildcard of the
    /// model can take; the others can only fall to the open content.
    /// </summary>
    private static HashSet<XsdName> NamesOfModel(XsdSchema schema, XsdParticle particle, XsdName[] names)
    {
        List<IXsdTerm> leaves = new();
        List<XsdParticle> stack = [particle];
        HashSet<XsdModelGroup> seen = new();
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.max == 0)
                continue;
            if (p.term is not XsdModelGroup mg)
                leaves.Add(p.term);
            else
                if (seen.Add(mg))
                    stack.AddRange(mg.particles);
        }
        HashSet<XsdName> ret = new(names);
        ret.RemoveWhere(name => !leaves.Exists(leaf => leaf is XsdElementDecl decl ? schema.MatchesElementName(decl, name)
            : leaf is XsdWildcard wc && wc.Matches(name)));
        return ret;
    }

    /// <summary>
    /// go-xslt <code>greedyOpenAttribution</code>: decide, left to right, which
    /// children the model takes and which fall to the interleave open wildcard. At
    /// each index the model consumes the child if a full parse with all earlier
    /// pins still exists (open025: a repeatable model element takes the repeat;
    /// open047: an earlier same-named child pinned to the model leaves the later
    /// one to the wildcard). A parse with a run of children pinned to the model is
    /// one with each part of the run pinned too, so the end of the run is found by
    /// doubling steps and bisection instead of one trial parse per child.
    /// </summary>
    internal static BitSet? GreedyOpenAttribution(XsdSchema schema, XsdParticle? particle, List<IXdmNode> kids, XsdOpenContent openContent)
    {
        if (openContent.wildcard == null ||
            !XsdOpenContent.ModeInterleave.Equals(openContent.mode) ||
            particle == null)
            return null;
        BitSet open = new BitSet();
        XsdName[] names = NamesOf(kids);
        long work = WorkBudget;
        // Without a parse nothing is pinned; the caller's overall match already
        // decided validity. With one, a child the model cannot take is open content.
        if (!TryImpl(schema, particle, names, openContent.wildcard, new BitSet(), new BitSet(), ref work))
            return open;
        HashSet<XsdName> modelNames = NamesOfModel(schema, particle, names);
        int[] candidates = Enumerable.Range(0, names.Length).Where(i => modelNames.Contains(names[i])).ToArray();
        for (int i = 0; i < names.Length; i++)
            if (!modelNames.Contains(names[i]))
                open.Set(i);
        BitSet model = new BitSet();
        for (int from = 0; from < candidates.Length;)
        {
            // The model takes the candidates from..taken-1 and not those from..failed-1
            int taken = from;
            int failed = candidates.Length + 1;
            int probe = from + 1;
            while (taken + 1 < failed)
            {
                BitSet pins = model.Clone();
                for (int i = from; i < probe; i++)
                    pins.Set(candidates[i]);
                if (TryImpl(schema, particle, names, openContent.wildcard, open, pins, ref work))
                {
                    taken = probe;
                    model = pins;
                }
                else
                    failed = probe;
                probe = failed > candidates.Length ? Math.Min(candidates.Length, from + 2 * (taken - from)) : taken + (failed - taken) / 2;
            }
            if (taken < candidates.Length)
                open.Set(candidates[taken]);
            from = taken + 1;
        }
        return open;
    }
    /// <summary>
    /// Which declaration governs a child that several declarations of its name
    /// in the model could take (XSD 1.1 section 3.4.4.2, XSD 1.0 section 3.9.4
    /// clause 2.3), for a model whose automaton cannot be built: the content is
    /// matched once per candidate with the child pinned to the particles of that
    /// declaration, by the matcher that decides the content. An element particle
    /// goes before a wildcard (XSD 1.1 section 3.8.6.4, note), so the pinned child
    /// is never given to one.
    /// </summary>
    internal static XsdElementDecl? AttributedDecl(XsdSchema schema, XsdParticle particle, XsdOpenContent? openContent, List<IXdmNode> kids, int index)
    {
        if (kids.Count > MaxNfaChildren)
            return null;
        XsdName[] names = NamesOf(kids);
        XsdName name = names[index];
        // The declarations of the model that can take the name, each once
        List<XsdElementDecl> candidates = new();
        List<XsdParticle> stack = [particle];
        HashSet<XsdModelGroup> seen = new();
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.max == 0)
                continue;
            if (p.term is XsdElementDecl decl)
            {
                if (schema.MatchesElementName(decl, name) && !candidates.Exists(x => x == decl))
                    candidates.Add(decl);
            }
            else
                if (p.term is XsdModelGroup mg && seen.Add(mg))
                    stack.AddRange(mg.particles);
        }
        XsdElementDecl? ret = null;
        foreach (var candidate in candidates)
        {
            XsdMatchResult result = MatchOpen(schema, particle, names, openContent, index, candidate);
            if (!result.Decided)
                return null;
            if (result.Matched)
            {
                if (ret != null)
                    return null;
                ret = candidate;
            }
        }
        return ret;
    }
}
