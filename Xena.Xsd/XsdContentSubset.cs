// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;

namespace Xena.Xsd;

/// <summary>
/// Content Type Restricts (XSD 1.1 Part 1 section 3.4.6.4) by what the two
/// content models match (go-xslt <code>modelsubset.go</code>): every sequence of
/// elements the derived model takes is one the base takes (clause 1), and what
/// the base binds each of them to subsumes what the derived one binds it to
/// (clause 2). The two models are read side by side through their automata
/// (XsdExplain.buildSubsetNfa, exact, xs:all as an automaton over the
/// member counts), each child taken along the validation-path (an element
/// particle before a competing wildcard, open content only for what the model
/// has no path for), over an alphabet of names that stands for all names: every
/// name a model mentions, its substitution group members, and for wildcards one
/// unmentioned name of every namespace mentioned and of one that is not.
/// 
/// The answer is ESubsetAnswer.UNKNOWN where the work is too much (an
/// automaton that cannot be built, more than .MAX_NAMES names,
/// .MAX_PAIRS pairs of state sets, .MAX_STEPS steps or
/// .MAX_WORK state visits) or a binding of clause 2 is not plainly
/// subsumed on a path that the derived model can finish: the caller then
/// compares the particles as XSD 1.0 does. Every walk is iterative; the automata
/// follow the group nesting only to a fixed depth.
/// </summary>
sealed class XsdContentSubset
{
    /// <summary>A name or a namespace that no schema has (a NUL character).</summary>
    internal static readonly string Unmentioned = "\0";
    /// <summary>Pairs of state sets explored.</summary>
    private const int MaxPairs = 4000;
    /// <summary>Pairs times names.</summary>
    private const int MaxSteps = 60000;
    /// <summary>Names of the alphabet.</summary>
    private const int MaxNames = 400;
    /// <summary>States visited while stepping.</summary>
    private const long MaxWork = 20_000_000L;
    /// <summary>Children listed in a refusal message.</summary>
    private const int MaxRefusalNames = 12;

    /// <summary>The answer of XsdContentSubset.contentSubset.</summary>
    internal enum SubsetAnswer
    {
        /// <summary>Too much work, or clause 2 is not plain.</summary>
        Unknown,
        /// <summary>The base refuses a sequence the derived model takes.</summary>
        No,
            Yes
    }

    /// <summary>
    /// Where reading some children can have led: the closed state set of the
    /// automaton, and whether the model is finished with the children after it
    /// all taken by open content of mode suffix.
    /// </summary>
    private sealed record State(BitSet Set, bool Tail)
    {
        internal static readonly State Dead = new State(new BitSet(), false);

        internal bool IsDead => Set.IsEmpty && !Tail;
    }

    /// <summary>A pair of states of the derived and the base model.</summary>
    private sealed record PairKey(State Derived, State Base)
    {}

    /// <summary>The state after a child and the terms that took it.</summary>
    private sealed record StepResult(State State, List<IXsdTerm> Takers)
    {}

    /// <summary>One explored pair of states.</summary>
    private sealed class Pair
    {
        internal readonly State derived;
        internal readonly State @base;
        /// <summary>The pairs that lead here, the first the one it was found from.</summary>
        internal readonly List<int> from = new();
        /// <summary>The child that led here first.</summary>
        internal readonly XsdName? by;
        /// <summary>Whether the derived model can be finished from here.</summary>
        internal bool live;

        internal Pair(State derived, State @base, XsdName? by)
        {
            this.derived = derived;
            this.@base = @base;
            this.by = by;
        }
    }

    /// <summary>The children of one content model, with its open content.</summary>
    private sealed class Run
    {
        private readonly XsdContentSubset outer;
        private readonly XsdExplain.Nfa nfa;
        /// <summary>Open content of mode interleave.</summary>
        private readonly XsdWildcard? interleave;
        /// <summary>Open content of mode suffix.</summary>
        private readonly XsdWildcard? suffix;

        internal Run(XsdContentSubset outer, XsdExplain.Nfa nfa, XsdOpenContent? oc)
        {
            this.outer = outer;
            this.nfa = nfa;
            bool open = oc != null && oc.wildcard != null && !XsdOpenContent.ModeNone.Equals(oc.mode);
            this.interleave = open && XsdOpenContent.ModeInterleave.Equals(oc!.mode) ? oc.wildcard : null!;
            this.suffix = open && !XsdOpenContent.ModeInterleave.Equals(oc!.mode) ? oc.wildcard : null;
        }

        internal State Start()
        {
            BitSet start = new BitSet();
            start.Set(this.nfa.start);
            return new State(this.nfa.Closure(start), false);
        }

        internal bool Accepts(State state)
        {
            return state.Tail || state.Set.Get(this.nfa.accept);
        }

        /// <summary>
        /// Read one child: the model takes it along the validation-path where it
        /// can, open content of mode interleave otherwise (the state stays), open
        /// content of mode suffix once the model is finished.
        /// </summary>
        internal StepResult Step(State state, XsdName name)
        {
            List<IXsdTerm> takers = new();
            if (!state.Set.IsEmpty)
            {
                List<XsdExplain.Label> labels = new();
                BitSet next = XsdExplain.StepValidationPath(this.outer.schema, this.nfa, state.Set, name, labels);
                this.outer.work += state.Set.Cardinality() + next.Cardinality();
                if (!next.IsEmpty)
                {
                    foreach (var label in labels)
                        takers.Add(label.decl != null ? label.decl : label.wildcard!);
                    return new StepResult(new State(next, false), takers);
                }
            }
            if (this.interleave != null && this.interleave.Matches(name))
            {
                takers.Add(this.interleave);
                return new StepResult(new State(state.Set, false), takers);
            }
            if (this.suffix != null && Accepts(state) && this.suffix.Matches(name))
            {
                takers.Add(this.suffix);
                return new StepResult(new State(new BitSet(), true), takers);
            }
            return new StepResult(State.Dead, takers);
        }
    }

    private readonly XsdSchema schema;
    private readonly XsdRestrictionChecker rc;
    private long work;
    /// <summary>After ESubsetAnswer.NO: a shortest sequence the base refuses.</summary>
    private List<XsdName>? refused;

    internal XsdContentSubset(XsdSchema schema, XsdRestrictionChecker rc)
    {
        this.schema = schema;
        this.rc = rc;
    }

    /// <summary>
    /// Add the names of a wildcard and of its parts (iteratively): its excluded
    /// names, and an unmentioned name of each namespace it mentions, of its target
    /// namespace, of no namespace and of an unmentioned namespace.
    /// </summary>
    private static void AddWildcardNames(XsdWildcard wildcard, HashSet<XsdName> names)
    {
        List<XsdWildcard> stack = new();
        HashSet<XsdWildcard> seen = new();
        stack.Add(wildcard);
        while (stack.Count != 0)
        {
            XsdWildcard w = stack.RemoveLast();
            if (!seen.Add(w))
                continue;
            stack.AddRange(w.parts);
            names.UnionWith(w.notNames);
            names.UnionWith(w.notDefNames);
            foreach (var ns in w.namespaces)
                names.Add(new XsdName(ns, Unmentioned));
            foreach (var ns in w.notNS)
                names.Add(new XsdName(ns, Unmentioned));
            names.Add(new XsdName(w.targetNS, Unmentioned));
            names.Add(new XsdName("", Unmentioned));
            names.Add(new XsdName(Unmentioned, Unmentioned));
        }
    }

    /// <summary>Add the members of the substitution group of a head, transitively (iteratively).</summary>
    private void AddSubstitutionMembers(XsdName head, HashSet<XsdName> names)
    {
        List<XsdName> stack = new();
        stack.Add(head);
        while (stack.Count != 0)
        {
            List<XsdElementDecl>? members = this.schema.substMembers.Get(stack.RemoveLast());
            if (members != null)
                foreach (var member in members)
                    if (names.Add(member.name))
                        stack.Add(member.name);
        }
    }

    /// <summary>
    /// Add the names of a content model (iteratively): its elements with the
    /// members of their substitution groups, and the names of its wildcards.
    /// </summary>
    private bool AddModelNames(XsdParticle? particle, HashSet<XsdName> names)
    {
        bool wild = false;
        List<XsdParticle> stack = new();
        HashSet<XsdModelGroup> groups = new();
        if (particle != null)
            stack.Add(particle);
        while (stack.Count != 0)
        {
            XsdParticle cur = stack.RemoveLast();
            if (cur.max == 0)
                continue;
            switch (cur.term)
            {
                case XsdElementDecl decl :
                {
                    names.Add(decl.name);
                    if (this.schema.elements.Get(decl.name) == decl)
                        AddSubstitutionMembers(decl.name, names);
                }
break;
                case XsdWildcard wc :
                {
                    wild = true;
                    AddWildcardNames(wc, names);
                }
break;
                case XsdModelGroup mg :
                {
                    if (groups.Add(mg))
                        // Reversed, so that the names come in the order of the model
                        for (int i = mg.particles.Count - 1; i >= 0; i--)
                            stack.Add(mg.particles[i]);
                }
break;
            }
        }
        return wild;
    }

    /// <summary>
    /// The names that stand for all there are (go-xslt <code>subsetNames</code>):
    /// those of the derived model, and if it has a wildcard (or open content)
    /// those of the base too; otherwise the derived model takes no name but its
    /// own.
    /// </summary>
    private List<XsdName>? GetNames(XsdParticle? derived, XsdOpenContent? derivedOC, XsdParticle? @base, XsdOpenContent? baseOC)
    {
        HashSet<XsdName> names = new();
        bool wild = AddModelNames(derived, names);
        if (derivedOC != null && derivedOC.wildcard != null)
        {
            wild = true;
            AddWildcardNames(derivedOC.wildcard, names);
        }
        if (wild)
        {
            AddModelNames(@base, names);
            if (baseOC != null && baseOC.wildcard != null)
                AddWildcardNames(baseOC.wildcard, names);
        }
        return names.Count <= MaxNames ? new(names) : null;
    }

    /// <summary>
    /// The declarations that govern an element of the name: for a member of a
    /// substitution group its own.
    /// </summary>
    private bool DeclSubsumes(XsdElementDecl baseIn, XsdElementDecl derivedIn, XsdName name)
    {
        XsdElementDecl? @base = baseIn.name.Equals(name) ? baseIn : this.schema.elements.Get(name);
        XsdElementDecl? derived = derivedIn.name.Equals(name) ? derivedIn : this.schema.elements.Get(name);
        return @base != null && derived != null && (@base == derived || this.rc.ElementRestrictsElement(derived, @base));
    }

    /// <summary>
    /// Whether what the base takes a child of the name with subsumes what the
    /// derived model takes it with (clause 2).
    /// </summary>
    private bool BindingSubsumes(IXsdTerm @base, IXsdTerm derived, XsdName name)
    {
        if (@base is XsdWildcard bw)
        {
            if (XsdWildcard.ProcessSkip.Equals(bw.process))
                return true;
            if (derived is XsdWildcard dw)
                return XsdWildcard.ProcessRank(dw.process) >= XsdWildcard.ProcessRank(bw.process);
            XsdElementDecl? global = this.schema.elements.Get(name);
            if (global == null)
                return XsdWildcard.ProcessLax.Equals(bw.process);
            return derived is XsdElementDecl de && DeclSubsumes(global, de, name);
        }
        if (@base is XsdElementDecl be)
            return derived is XsdElementDecl de && DeclSubsumes(be, de, name);
        return false;
    }

    /// <summary>Whether every term of the base that takes the child subsumes every one of the derived model.</summary>
    private bool BindingsSubsume(List<IXsdTerm> @base, List<IXsdTerm> derived, XsdName name)
    {
        foreach (var b in @base)
            foreach (var d in derived)
                if (!BindingSubsumes(b, d, name))
                    return false;
        return true;
    }

    /// <summary>Compare the content model of a restriction with that of its base.</summary>
    internal SubsetAnswer ContentSubset(XsdParticle? derived, XsdOpenContent? derivedOC, XsdParticle? @base, XsdOpenContent? baseOC)
    {
        this.refused = null;
        this.work = 0;
        List<XsdName>? names = GetNames(derived, derivedOC, @base, baseOC);
        if (names == null)
            return SubsetAnswer.Unknown;
        XsdExplain.Nfa? derivedNfa = XsdExplain.BuildSubsetNfa(derived);
        XsdExplain.Nfa? baseNfa = derivedNfa == null ? null : XsdExplain.BuildSubsetNfa(@base);
        if (baseNfa == null)
            return SubsetAnswer.Unknown;
        Run dr = new Run(this, derivedNfa!, derivedOC);
        Run br = new Run(this, baseNfa, baseOC);
        List<Pair> pairs = new();
        Dictionary<PairKey, int> known = new();
        Pair start = new Pair(dr.Start(), br.Start(), null);
        pairs.Add(start);
        known[new PairKey(start.derived, start.@base)] = (0);
        // Steps that clause 2 may not allow, as from and to indexes
        List<int[]> doubtful = new();
        int steps = 0;
        for (int i = 0; i < pairs.Count; i++)
        {
            Pair pair = pairs[i];
            foreach (var name in names)
            {
                if (++steps > MaxSteps)
                    return SubsetAnswer.Unknown;
                StepResult ds = dr.Step(pair.derived, name);
                if (ds.State.IsDead)
                    continue;
                StepResult? bs = pair.@base.IsDead ? null : br.Step(pair.@base, name);
                if (this.work > MaxWork)
                    return SubsetAnswer.Unknown;
                State nb = bs == null || bs.State.IsDead ? State.Dead : bs.State;
                PairKey key = new PairKey(ds.State, nb);
                int? to = known.GetValueOrDefault(key);
                int toCount;
                if (to != null)
                    toCount = to.Value;
                else
                {
                    toCount = pairs.Count;
                    if (toCount == MaxPairs)
                        return SubsetAnswer.Unknown;
                    known[key] = (toCount);
                    pairs.Add(new Pair(ds.State, nb, name));
                }
                pairs[toCount].from.Add((i));
                if (!nb.IsDead && !BindingsSubsume(bs!.Takers, ds.Takers, name))
                    doubtful.Add(new int[] { i, toCount });
            }
        }
        // A pair counts only if the derived model can be finished from it
        List<int> todo = new();
        for (int i = 0; i < pairs.Count; i++)
        {
            Pair pair = pairs[i];
            if (dr.Accepts(pair.derived))
            {
                if (pair.@base.IsDead || !br.Accepts(pair.@base))
                {
                    // The way here, from the first pair each was found from: a shortest one
                    List<XsdName> refused = new();
                    for (int j = i; j > 0; j = pairs[j].from[0])
                        refused.Add(pairs[j].by!);
                    refused.Reverse();
                    this.refused = refused;
                    return SubsetAnswer.No;
                }
                pair.live = true;
                todo.Add((i));
            }
        }
        while (todo.Count != 0)
            foreach (var from in pairs[todo.RemoveLast()].from)
            {
                Pair prev = pairs[from];
                if (!prev.live)
                {
                    prev.live = true;
                    todo.Add(from);
                }
            }
        foreach (var step in doubtful)
            if (pairs[step[1]].live)
                return SubsetAnswer.Unknown;
        return SubsetAnswer.Yes;
    }


    internal string Refusal
    {
        get
        {
            if (this.refused == null)
                return "";
            if (this.refused.Count == 0)
                return ", which does not allow empty content";
            StringBuilder sb = new StringBuilder(", which does not allow the children ");
            for (int i = 0; i < this.refused.Count; i++)
            {
                if (i == MaxRefusalNames)
                {
                    sb.Append(", ...");
                    break;
                }
                if (i > 0)
                    sb.Append(", ");
                XsdName name = this.refused[i];
                if (!Unmentioned.Equals(name.Local))
                    sb.Append(name.ToString());
                else
                    if (Unmentioned.Equals(name.Space))
                        sb.Append("an element of another namespace");
                    else
                        sb.Append("another element of namespace '").Append(name.Space).Append("'");
            }
            return sb.ToString();
        }
    }
}
