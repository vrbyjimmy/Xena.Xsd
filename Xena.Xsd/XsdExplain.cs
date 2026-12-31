// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Explaining a content-model mismatch (go-xslt <code>explain.go</code>).
/// 
/// The matcher (XsdContentMatcher) decides whether children satisfy a
/// content model; it cannot say what is wrong. When it has said "no" (and only
/// then), this class replays the children through a small position automaton
/// built from the same particle tree and names the defects one by one: a
/// required element that is missing, an element that occurs more often than
/// allowed, one that is not allowed at all, one that stands in the wrong place.
/// The repair it assumes is always the cheapest one - fewest missing elements (a
/// shortest path through the automaton) - so that independent defects are
/// reported independently.
/// 
/// Nothing here decides validity. A model it cannot express (<code>xs:all</code>,
/// open content, huge occurrence bounds) yields no explanation, and the caller
/// keeps the generic diagnostic. Every walk is iterative or bounded: the group
/// nesting that is followed is limited to .MAX_GROUP_DEPTH.
/// </summary>
sealed class XsdExplain
{
    /// <summary>Beyond this many automaton states the model is not explained.</summary>
    private const int NfaMaxStates = 60000;
    /// <summary>The largest min / (max-min) that is unrolled copy by copy.</summary>
    private const int NfaMaxUnroll = 120;
    /// <summary>Defects reported per parent.</summary>
    private const int NfaMaxErrors = 100;
    /// <summary>The deepest group nesting the automaton follows.</summary>
    private const int MaxGroupDepth = 100;
    /// <summary>Beyond this many states the automaton of .buildSubsetNfa is not built.</summary>
    private const int SubsetMaxStates = 10000;
    /// <summary>The most count vectors (states) of one xs:all in .buildSubsetNfa.</summary>
    private const int AllMaxVectors = 4096;
    /// <summary>The most children explained.</summary>
    private const int MaxKids = 5000;
    private static readonly int Inf = int.MaxValue >> 1;

    /// <summary>The kinds of XsdError.kind().</summary>
    internal const string KindMissing = "missing";
    internal const string KindTooMany = "too-many";
    internal const string KindUnexpected = "unexpected";
    internal const string KindOrder = "order";

    private static readonly XsdExplain Instance = new XsdExplain();

    private XsdExplain()
    {}

    /// <summary>An enclosing group together with the particle that holds it (the group's own occurrence bounds).</summary>
    internal sealed record AncEntry(XsdModelGroup Group, XsdParticle Particle)
    {}

    /// <summary>An edge label: an element declaration or a wildcard with the context it stands in.</summary>
    internal sealed class Label
    {
        internal readonly XsdElementDecl decl;
        internal readonly XsdWildcard wildcard;
        internal readonly XsdParticle part;
        internal readonly List<AncEntry> anc;

        internal Label(XsdElementDecl? decl, XsdWildcard? wildcard, XsdParticle part, List<AncEntry> anc)
        {
            this.decl = decl;
            this.wildcard = wildcard;
            this.part = part;
            this.anc = anc;
        }
    }

    /// <summary>A labelled edge of the automaton: the target state and its label.</summary>
    internal sealed record Edge(int To, Label Label)
    {}

    /// <summary>A growable int array.</summary>
    internal sealed class IntList
    {
        private int[] data = new int[4];
        private int size;

        internal void Add(int n)
        {
            if (this.size == this.data.Length)
                this.data = Arith.CopyOf(data, this.size * 2);
            this.data[this.size++] = n;
        }

        internal int Get(int i)
        {
            return this.data[i];
        }

        internal int Size()
        {
            return this.size;
        }
    }

    /// <summary>The position automaton: states, epsilon edges, labelled edges and both reversed.</summary>
    internal sealed class Nfa
    {
        internal readonly List<IntList> eps = new();
        internal readonly List<List<Edge>> @out = new();
        internal readonly List<IntList> revEps = new();
        /// <summary>Reverse labelled edges: source states.</summary>
        internal readonly List<IntList> revOut = new();
        internal int start;
        internal int accept;

        internal int Size()
        {
            return this.eps.Count;
        }

        /// <summary>
        /// The epsilon closure of a state set: the states plus every state reachable
        /// from them over epsilon edges only, found with an explicit stack.
        /// </summary>
        internal BitSet Closure(BitSet set)
        {
            BitSet ret = (BitSet)set.Clone();
            int[] stack = new int[16];
            int sp = 0;
            for (int q = set.NextSetBit(0); q >= 0; q = set.NextSetBit(q + 1))
            {
                if (sp == stack.Length)
                    stack = Arith.CopyOf(stack, sp * 2);
                stack[sp++] = q;
            }
            while (sp > 0)
            {
                IntList eps = this.eps.Get(stack[--sp]);
                for (int i = 0; i < eps.Count; i++)
                {
                    int e = eps.Get(i);
                    if (!ret.Get(e))
                    {
                        ret.Set(e);
                        if (sp == stack.Length)
                            stack = Arith.CopyOf(stack, sp * 2);
                        stack[sp++] = e;
                    }
                }
            }
            return ret;
        }
    }

    /// <summary>Builds the automaton of a particle with its occurrence bounds, unrolled.</summary>
    private sealed class NfaBuilder
    {
        internal readonly Nfa nfa = new Nfa();
        internal List<AncEntry> anc = new();
        internal int depth;
        internal bool fail;
        /// <summary>
        /// Build a loop for bounds too large to unroll instead of failing: the
        /// automaton then accepts more than the model, never less (for
        /// XsdDeclAttribution, which only follows children through the
        /// model).
        /// </summary>
        internal bool loose;
        /// <summary>
        /// Build an xs:all as an automaton over the occurrence counts of its
        /// members instead of failing (for .buildSubsetNfa).
        /// </summary>
        internal bool allGroups;
        /// <summary>The most states; beyond it the build fails.</summary>
        internal int maxStates = NfaMaxStates;

        /// <summary>
        /// Add a new state without edges. Once the automaton holds
        /// .m_nMaxStates states nothing is added: the builder is marked as
        /// failed and state 0 is returned.
        /// </summary>
        internal int State()
        {
            if (this.nfa.Count >= this.maxStates)
            {
                this.fail = true;
                return 0;
            }
            this.nfa.eps.Add(new IntList());
            this.nfa.@out.Add(new());
            this.nfa.revEps.Add(new IntList());
            this.nfa.revOut.Add(new IntList());
            return this.nfa.Count - 1;
        }

        /// <summary>Add an epsilon edge and its reverse; ignored once the build has failed.</summary>
        internal void EpsEdge(int from, int to)
        {
            if (this.fail)
                return;
            this.nfa.eps.Get(from).Add(to);
            this.nfa.revEps.Get(to).Add(from);
        }

        /// <summary>Add a labelled edge and its reverse; ignored once the build has failed.</summary>
        internal void Edge(int from, int to, Label label)
        {
            if (this.fail)
                return;
            this.nfa.@out.Get(from).Add(new Edge(to, label));
            this.nfa.revOut.Get(to).Add(from);
        }


        internal int[] Particle(XsdParticle particleIn)
        {
            XsdParticle particle = particleIn;
            if (this.loose &&
                (particle.min > NfaMaxUnroll ||
                (particle.max != XsdConstants.Unbounded && (long)particle.max - particle.min > NfaMaxUnroll)))
                particle = new XsdParticle(Math.Min(particle.min, 1), XsdConstants.Unbounded, particle.term);
            int @in = State();
            int cur = @in;
            if (particle.min > NfaMaxUnroll)
            {
                this.fail = true;
                return new int[] { @in, @in };
            }
            for (int i = 0; i < particle.min && !this.fail; i++)
            {
                int[] term = Term(particle);
                EpsEdge(cur, term[0]);
                cur = term[1];
            }
            if (particle.max == XsdConstants.Unbounded)
            {
                int hub = State();
                EpsEdge(cur, hub);
                int[] term = Term(particle);
                EpsEdge(hub, term[0]);
                EpsEdge(term[1], hub);
                return new int[] { @in, hub };
            }
            long opt = (long)particle.max - particle.min;
            if (opt > NfaMaxUnroll)
            {
                this.fail = true;
                return new int[] { @in, @in };
            }
            int exit = State();
            for (int i = 0; i < opt && !this.fail; i++)
            {
                EpsEdge(cur, exit);
                int[] term = Term(particle);
                EpsEdge(cur, term[0]);
                cur = term[1];
            }
            EpsEdge(cur, exit);
            return new int[] { @in, exit };
        }

        /// <summary>
        /// Build one occurrence of an xs:all between nIn and nOut: a state per
        /// vector of member occurrence counts, an edge for each member with room
        /// from a vector to the one with that member's count raised, and an epsilon
        /// edge to nOut from every vector that meets all minOccurs. A member without
        /// upper bound is counted up to max(minOccurs, 1), where it loops. The
        /// members are elements and wildcards (an xs:all holds nothing else);
        /// anything else, a bound above .NFA_MAX_UNROLL or more than
        /// .ALL_MAX_VECTORS vectors fails the build.
        /// </summary>
        internal void AllGroup(XsdModelGroup mg, int @in, int @out)
        {
            List<XsdParticle> members = XsdContentMatcher.AllMembers(mg);
            if (members == null)
            {
                this.fail = true;
                return;
            }
            int membersCount = members.Count;
            int[] cap = new int[membersCount];
            int[] radix = new int[membersCount];
            int vectors = 1;
            for (int i = 0; i < membersCount; i++)
            {
                XsdParticle sub = members.Get(i);
                if (!(sub.term is XsdElementDecl) && !(sub.term is XsdWildcard))
                {
                    this.fail = true;
                    return;
                }
                cap[i] = sub.max == XsdConstants.Unbounded ? Math.Max(sub.min, 1) : sub.max;
                if (cap[i] > NfaMaxUnroll || (long)vectors * (cap[i] + 1) > AllMaxVectors)
                {
                    this.fail = true;
                    return;
                }
                radix[i] = vectors;
                vectors *= cap[i] + 1;
            }
            int first = this.nfa.Count;
            for (int v = 0; v < vectors; v++)
                State();
            if (this.fail)
                return;
            EpsEdge(@in, first);
            for (int v = 0; v < vectors; v++)
            {
                bool done = true;
                for (int i = 0; i < membersCount; i++)
                {
                    XsdParticle sub = members.Get(i);
                    int count = (v / radix[i]) % (cap[i] + 1);
                    Label label = sub.term is XsdElementDecl decl ? new Label(decl, null, sub, this.anc)
                                                                                                                                                                        : new Label(null, (XsdWildcard)sub.term, sub, this.anc);
                    if (count < cap[i])
                        Edge(first + v, first + v + radix[i], label);
                    else
                        if (sub.max == XsdConstants.Unbounded)
                            Edge(first + v, first + v, label);
                    if (count < sub.min)
                        done = false;
                }
                if (done)
                    EpsEdge(first + v, @out);
            }
        }


        internal int[] Term(XsdParticle particle)
        {
            int @in = State();
            int @out = State();
            int[] ret = new int[] { @in, @out };
            if (this.fail)
                return ret;
            if (particle.term is XsdElementDecl decl)
                Edge(@in, @out, new Label(decl, null, particle, this.anc));
            else
                if (particle.term is XsdWildcard wc)
                    Edge(@in, @out, new Label(null, wc, particle, this.anc));
                else
                    if (particle.term is XsdModelGroup mg)
                    {
                        if ((mg.compositor == XsdCompositor.All && !this.allGroups) || this.depth > MaxGroupDepth)
                        {
                            this.fail = true;
                            return ret;
                        }
                        List<AncEntry> saved = this.anc;
                        List<AncEntry> @new = new(saved.Count + 1);
                        @new.Add(new AncEntry(mg, particle));
                        @new.AddAll(saved);
                        this.anc = @new;
                        this.depth++;
                        if (mg.compositor == XsdCompositor.All)
                            AllGroup(mg, @in, @out);
                        else
                            if (mg.compositor == XsdCompositor.Choice)
                            {
                                foreach (var sub in mg.particles)
                                {
                                    int[] frag = Particle(sub);
                                    EpsEdge(@in, frag[0]);
                                    EpsEdge(frag[1], @out);
                                }
                            }
                            else
                            {
                                int cur = @in;
                                foreach (var sub in mg.particles)
                                {
                                    int[] frag = Particle(sub);
                                    EpsEdge(cur, frag[0]);
                                    cur = frag[1];
                                }
                                EpsEdge(cur, @out);
                            }
                        this.depth--;
                        this.anc = saved;
                    }
                    else
                        this.fail = true;
            return ret;
        }
    }

    /// <summary>
    /// Build the position automaton of a particle with its occurrence bounds:
    /// the start state is the entry of the particle, the accepting state its
    /// exit.
    /// </summary>
    private static Nfa? BuildNfa(XsdParticle particle)
    {
        return BuildNfa(particle, false);
    }

    private static Nfa? BuildNfa(XsdParticle particle, bool loose)
    {
        NfaBuilder builder = new NfaBuilder();
        builder.loose = loose;
        int[] frag = builder.Particle(particle);
        if (builder.fail)
            return null;
        builder.nfa.start = frag[0];
        builder.nfa.accept = frag[1];
        return builder.nfa;
    }

    /// <summary>
    /// Build the automaton XsdDeclAttribution follows the children through
    /// (go-xslt <code>buildAttributionNFA</code>): occurrence bounds too large to
    /// unroll become loops instead of failing the build.
    /// </summary>
    internal static Nfa? BuildAttributionNfa(XsdParticle? particle)
    {
        return particle == null ? null : BuildNfa(particle, true);
    }

    /// <summary>
    /// Build the automaton .hasValidationPath follows the children
    /// through: the exact one, since a loop for large bounds would let an element
    /// particle take a child that the model gives to a wildcard.
    /// </summary>
    internal static Nfa? BuildValidationPathNfa(XsdParticle particle)
    {
        return BuildNfa(particle, false);
    }

    /// <summary>
    /// Build the automaton XsdContentSubset compares two content models
    /// with: the exact one, with xs:all groups as automata over the occurrence
    /// counts of their members, and with at most .SUBSET_MAX_STATES
    /// states.
    /// </summary>
    internal static Nfa? BuildSubsetNfa(XsdParticle? particle)
    {
        NfaBuilder builder = new NfaBuilder();
        builder.allGroups = true;
        builder.maxStates = SubsetMaxStates;
        if (particle == null)
        {
            int state = builder.State();
            builder.nfa.start = state;
            builder.nfa.accept = state;
            return builder.nfa;
        }
        int[] frag = builder.Particle(particle);
        if (builder.fail)
            return null;
        builder.nfa.start = frag[0];
        builder.nfa.accept = frag[1];
        return builder.nfa;
    }

    /// <summary>
    /// Read one child along the validation-path (XSD 1.1 section 3.8.4.2) from a
    /// closed state set: where an element edge accepts the child, the wildcard
    /// edges that accept it are not followed.
    /// </summary>
    internal static BitSet StepValidationPath(XsdSchema schema, Nfa nfa, BitSet cur, XsdName name, List<Label>? takers)
    {
        BitSet byElement = new BitSet();
        BitSet byWildcard = new BitSet();
        for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
            foreach (var edge in nfa.@out.Get(q))
                if (LabelMatches(schema, edge.Label, name))
                {
                    if (edge.Label .decl != null)
                        byElement.Set(edge.To);
                    else
                        byWildcard.Set(edge.To);
                }
        // An element particle goes before a competing wildcard
        bool element = !byElement.IsEmpty;
        BitSet next = element ? byElement : byWildcard;
        if (next.IsEmpty)
            return next;
        if (takers != null)
            for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
                foreach (var edge in nfa.@out.Get(q))
                    if ((edge.Label .decl != null) == element && LabelMatches(schema, edge.Label, name))
                        takers.Add(edge.Label);
        return nfa.Closure(next);
    }

    /// <summary>
    /// Whether a sequence of children has a validation-path in a content model
    /// (XSD 1.1 section 3.8.4.2): a path that takes a child with a wildcard
    /// particle only where no path of the children before it, the same up to
    /// there, takes it with an element particle. Followed through the automaton
    /// of the model as a set of states: where an element edge accepts a child,
    /// the wildcard edges that accept it are not followed. In a model that
    /// satisfies Unique Particle Attribution only an element particle and a
    /// wildcard particle can compete, so the states left after each child are
    /// those of one path, and the set decides exactly. The sequence must also be
    /// in the language of the model, which the caller checks first.
    /// </summary>
    internal static bool HasValidationPath(XsdSchema schema, Nfa nfa, XsdName[] names)
    {
        BitSet start = new BitSet();
        start.Set(nfa.start);
        BitSet cur = nfa.Closure(start);
        foreach (var name in names)
        {
            cur = StepValidationPath(schema, nfa, cur, name, null);
            if (cur.IsEmpty)
                return false;
        }
        return cur.Get(nfa.accept);
    }

    internal static bool LabelMatches(XsdSchema schema, Label label, XsdName name)
    {
        if (label.decl != null)
            return schema.MatchesElementName(label.decl, name);
        return label.wildcard.Matches(name);
    }

    /// <summary>The new (closed) state set after a child, and the labels the child was matched by.</summary>
    private sealed record StepResult(BitSet Next, List<Label> Labels)
    {}

    /// <summary>Consume one child from the state set cur.</summary>
    private static StepResult Step(XsdSchema schema, Nfa nfa, BitSet cur, XsdName name)
    {
        BitSet next = new BitSet();
        List<Label> labels = new();
        for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
            foreach (var edge in nfa.@out.Get(q))
                if (LabelMatches(schema, edge.Label, name))
                {
                    next.Set(edge.To);
                    labels.Add(edge.Label);
                }
        return new StepResult(nfa.Closure(next), labels);
    }

    /// <summary>
    /// For every state, the fewest labelled edges (elements that would have to be
    /// inserted) on a path to a goal state; epsilon edges are free.
    /// </summary>
    private static int[] DistToGoal(Nfa nfa, Func<int, bool> goal)
    {
        int[] dist = new int[nfa.Count];
        Array.Fill(dist, Inf);
        // 0-1 BFS on the reverse graph, as two alternating frontiers
        IntList cur = new IntList();
        IntList next = new IntList();
        for (int q = 0; q < dist.Length; q++)
            if (goal.Test(q))
            {
                dist[q] = 0;
                cur.Add(q);
            }
        for (int d = 0; cur.Count > 0; d++)
        {
            for (int i = 0; i < cur.Count; i++) // aCur grows while epsilon edges are followed
            {
                int q = cur.Get(i);
                if (dist[q] != d)
                    continue;
                IntList revEps = nfa.revEps.Get(q);
                for (int j = 0; j < revEps.Count; j++)
                {
                    int f = revEps.Get(j);
                    if (dist[f] > d)
                    {
                        dist[f] = d;
                        cur.Add(f);
                    }
                }
                IntList revOut = nfa.revOut.Get(q);
                for (int j = 0; j < revOut.Count; j++)
                {
                    int f = revOut.Get(j);
                    if (dist[f] > d + 1)
                    {
                        dist[f] = d + 1;
                        next.Add(f);
                    }
                }
            }
            cur = next;
            next = new IntList();
        }
        return dist;
    }

    /// <summary>The alternative labels at each step of a cheapest insertion path, and the closed state set reached.</summary>
    private sealed record Insertions(List<List<Label>> Steps, BitSet Reached)
    {}

    /// <summary>
    /// Walk a cheapest insertion path from cur (closed) to a goal state given
    /// dist.
    /// </summary>
    private static Insertions InsertionsImpl(Nfa nfa, BitSet curIn, int[] dist)
    {
        BitSet cur = curIn;
        int d = Inf;
        for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
            if (dist[q] < d)
                d = dist[q];
        List<List<Label>> steps = new();
        if (d >= Inf)
            return new Insertions(steps, cur);
        for (; d > 0; d--)
        {
            List<Label> alts = new();
            BitSet targets = new BitSet();
            for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
            {
                if (dist[q] != d)
                    continue;
                foreach (var edge in nfa.@out.Get(q))
                    if (dist[edge.To] == d - 1)
                    {
                        alts.Add(edge.Label);
                        targets.Set(edge.To);
                    }
            }
            steps.Add(alts);
            cur = nfa.Closure(targets);
        }
        return new Insertions(steps, cur);
    }

    /// <summary>One finding of ._explainContent.</summary>
    private sealed class CardDefect
    {
        internal readonly string kind;
        internal readonly IXdmNode kid;
        /// <summary>missing: the alternatives; order: what was expected</summary>
        internal readonly List<Label> alts;
        /// <summary>too-many: the label the earlier occurrences used</summary>
        internal readonly Label prev;
        /// <summary>too-many: the group that occurs more often than allowed</summary>
        internal readonly AncEntry group;

        internal CardDefect(string kind, IXdmNode? kid, List<Label>? alts, Label? prev, AncEntry? group)
        {
            this.kind = kind;
            this.kid = kid;
            this.alts = alts;
            this.prev = prev;
            this.group = group;
        }
    }

    /// <summary>The labels that could be consumed next from cur.</summary>
    private static List<Label> ExpectedFrom(Nfa nfa, BitSet cur)
    {
        List<Label> ret = new();
        HashSet<XsdElementDecl> seen = new();
        for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
            foreach (var edge in nfa.@out.Get(q))
            {
                if (edge.Label .decl != null && !seen.Add(edge.Label .decl))
                    continue;
                ret.Add(edge.Label);
            }
        return ret;
    }

    /// <summary>
    /// Find the enclosing group of the child just consumed that has used up its
    /// occurrences although the next child would be valid as the start of one more
    /// iteration of it - a second alternative of a choice that may occur once,
    /// say. That child is "too many" of the group, not out of order.
    /// </summary>
    private static AncEntry? ExhaustedGroup(XsdSchema schema, XsdParticle root, List<Label> last, XsdName name)
    {
        foreach (var label in last)
            foreach (var anc in label.anc)
            {
                if (anc.Particle() == root || anc.Particle().max == XsdConstants.Unbounded)
                    continue;
                Nfa nfa = BuildNfa(new XsdParticle(1, 1, anc.Group()));
                if (nfa == null)
                    continue;
                BitSet start = new BitSet();
                start.Set(nfa.start);
                if (!Step(schema, nfa, nfa.Closure(start), name).Next().IsEmpty)
                    return anc;
            }
        return null;
    }

    /// <summary>Name what keeps kids from satisfying p.</summary>
    private static List<CardDefect>? ExplainContent(XsdSchema schema, XsdParticle? particle, List<IXdmNode> kids)
    {
        if (particle == null || kids.Count > MaxKids)
            return null;
        Nfa nfa = BuildNfa(particle);
        if (nfa == null)
            return null;
        List<CardDefect> defects = new();
        HashSet<XsdElementDecl> declared = new();
        foreach (var edges in nfa.@out)
            foreach (var edge in edges)
                if (edge.Label .decl != null)
                    declared.Add(edge.Label .decl);
        BitSet start = new BitSet();
        start.Set(nfa.start);
        BitSet cur = nfa.Closure(start);
        List<Label> consumed = new();
        List<Label> lastLabels = new(); // the labels the previous child was matched by
        // elements reported as misplaced, expected to turn up later
        Dictionary<XsdElementDecl, int> moved = new();
        for (int i = 0; i < kids.Count; i++)
        {
            if (defects.Count >= NfaMaxErrors)
                return defects;
            IXdmNode kid = kids.Get(i);
            XsdName name = XsdInstanceValidator.NameOf(kid);
            StepResult step = Step(schema, nfa, cur, name);
            if (!step.Next().IsEmpty)
            {
                cur = step.Next();
                consumed.AddAll(step.Labels());
                lastLabels = step.Labels();
                continue;
            }
            // a misplaced element reported earlier turns up where it belongs
            XsdElementDecl movedDecl = null;
            foreach (var entry in moved.EntrySet())
                if (entry.Value .Value > 0 && schema.MatchesElementName(entry.Key, name))
                    movedDecl = entry.Key;
            if (movedDecl != null)
            {
                moved.Put(movedDecl, (moved.Get(movedDecl).Value - 1));
                continue;
            }
            int[] dist = DistToGoal(nfa, q => {
                foreach (var edge in nfa.@out.Get(q))
                    if (LabelMatches(schema, edge.Label, name))
                        return true;
                return false;
            });
            int best = Inf;
            for (int q = cur.NextSetBit(0); q >= 0; q = cur.NextSetBit(q + 1))
                if (dist[q] < best)
                    best = dist[q];
            if (best < Inf)
            {
                Insertions ins = InsertionsImpl(nfa, cur, dist);
                bool later = false;
                if (!ins.Steps().IsEmpty)
                    foreach (var alt in ins.Steps().Get(0))
                        for (int k = i + 1; k < kids.Count; k++)
                            if (LabelMatches(schema, alt, XsdInstanceValidator.NameOf(kids.Get(k))))
                                later = true;
                if (later)
                {
                    // the element that should come first is there, just later: this
                    // child is out of order rather than the other missing
                    defects.Add(new CardDefect(KindOrder, kid, ins.Steps().Get(0), null, null));
                    foreach (var alt in ins.Steps().Get(0))
                        if (alt.decl != null)
                        {
                            int? count = moved.Get(alt.decl);
                            moved.Put(alt.decl, (count == null ? 1 : count.Value + 1));
                        }
                    for (int s = 1; s < ins.Steps().Count; s++)
                        defects.Add(new CardDefect(KindMissing, null, ins.Steps().Get(s), null, null));
                }
                else
                    foreach (var alts in ins.Steps())
                        defects.Add(new CardDefect(KindMissing, null, alts, null, null));
                StepResult after = Step(schema, nfa, ins.Reached, name);
                cur = after.Next();
                consumed.AddAll(after.Labels());
                lastLabels = after.Labels();
                continue;
            }
            // nothing can be inserted to make the child acceptable: it is surplus
            Label prev = null;
            for (int j = consumed.Count - 1; j >= 0; j--)
                if (LabelMatches(schema, consumed.Get(j), name))
                {
                    prev = consumed.Get(j);
                    break;
                }
            AncEntry group = null;
            // The element's own wording wins; otherwise a group that has used up its
            // occurrences (below the content model itself) is the better culprit.
            if (prev == null || CardMessages(KindTooMany, new(prev)).IsEmpty)
                group = ExhaustedGroup(schema, particle, lastLabels, name);
            if (prev != null && group == null)
                defects.Add(new CardDefect(KindTooMany, kid, null, prev, null));
            else
                if (group != null)
                    defects.Add(new CardDefect(KindTooMany, kid, null, prev, group));
                else
                {
                    bool known = false;
                    foreach (var decl in declared)
                        if (schema.MatchesElementName(decl, name))
                        {
                            known = true;
                            break;
                        }
                    if (known)
                        defects.Add(new CardDefect(KindOrder, kid, ExpectedFrom(nfa, cur), null, null));
                    else
                        defects.Add(new CardDefect(KindUnexpected, kid, null, null, null));
                }
        }
        if (!cur.Get(nfa.accept))
        {
            int accept = nfa.accept;
            int[] dist = DistToGoal(nfa, q => q == accept);
            foreach (var alts in InsertionsImpl(nfa, cur, dist).Steps())
                defects.Add(new CardDefect(KindMissing, null, alts, null, null));
        }
        return defects;
    }

    /// <summary>
    /// Render an expanded name the way the instance writes it: the local name when
    /// the namespace is the default one there, prefix:local when a prefix is bound
    /// to it, Clark notation otherwise.
    /// </summary>
    private static string DisplayName(IXdmNode element, XsdName name)
    {
        if (name.Space .IsEmpty)
            return name.Local;
        Dictionary<string, string> ns = element.InScopeNamespaces;
        if (name.Space .Equals(ns.Get("")))
            return name.Local;
        string best = null;
        foreach (var entry in ns.EntrySet())
            if (!entry.Key .IsEmpty &&
                entry.Value .Equals(name.Space) &&
                (best == null || entry.Key .CompareTo(best) < 0))
                best = entry.Key;
        if (best != null)
            return best + ":" + name.Local;
        return Clark(name);
    }


    private static string Display(Label label, IXdmNode element)
    {
        if (label.decl != null)
            return DisplayName(element, label.decl.name);
        return "(any element)";
    }

    /// <summary>
    /// Join the display names of alternative labels with <code>" or "</code>,
    /// each distinct name once in the order first seen. If more than nMax (when
    /// positive) names remain, only the first nMax are shown followed by
    /// <code>" or …"</code>.
    /// </summary>
    private static string JoinAlts(IXdmNode element, List<Label> alts, int max)
    {
        List<string> names = new();
        HashSet<string> seen = new();
        foreach (var alt in alts)
        {
            string name = Display(alt, element);
            if (seen.Add(name))
                names.Add(name);
        }
        bool more = false;
        List<string> shown = names;
        if (max > 0 && names.Count > max)
        {
            shown = new(names.SubList(0, max));
            more = true;
        }
        string ret = string.Join(" or ", shown);
        return more ? ret + " or …" : ret;
    }

    /// <summary>
    /// Pick the msg:message entries that apply to a cardinality error of kind on
    /// the given labels: the declaration's own, else those of the innermost group
    /// that holds them all (an xs:choice's appinfo speaks for the alternatives).
    /// </summary>
    private static List<XsdMessage> CardMessages(string kind, List<Label> labels)
    {
        if (labels.IsEmpty)
            return new();
        HashSet<XsdElementDecl> distinct = new();
        foreach (var label in labels)
            distinct.Add(label.decl);
        Label first = labels.FirstOrNull;
        if (distinct.Count == 1 && first.decl != null)
        {
            List<XsdMessage> msgs = Filter(first.decl.msgs, kind);
            if (msgs.IsNotEmpty)
                return msgs;
        }
        foreach (var anc in first.anc)
        {
            bool inAll = true;
            for (int i = 1; i < labels.Count && inAll; i++)
            {
                bool found = false;
                foreach (var other in labels.Get(i).anc)
                    if (other.Group() == anc.Group())
                    {
                        found = true;
                        break;
                    }
                inAll = found;
            }
            if (inAll)
            {
                List<XsdMessage> msgs = Filter(anc.Group().msgs, kind);
                if (msgs.IsNotEmpty)
                    return msgs;
            }
        }
        return new();
    }


    private static List<XsdMessage> Filter(List<XsdMessage> msgs, string kind)
    {
        List<XsdMessage> ret = new();
        foreach (var msg in msgs)
            if (msg.On .IsEmpty || msg.On .Equals(kind))
                ret.Add(msg);
        return ret;
    }


    private static string Clark(XsdName name)
    {
        if (name.Space .IsEmpty)
            return name.Local;
        return "{" + name.Space + "}" + name.Local;
    }

    /// <summary>
    /// The element names a group is made of, depth first, for "the choice of A,
    /// B"; iterative, a group reached twice is listed once.
    /// </summary>
    private static List<string> GroupElementNames(IXdmNode element, XsdModelGroup group)
    {
        List<string> ret = new();
        HashSet<XsdModelGroup> seen = new();
        List<XsdModelGroup> groups = new();
        List<int> indexes = new();
        seen.Add(group);
        groups.Add(group);
        indexes.Add((0));
        while (groups.IsNotEmpty)
        {
            int top = groups.Count - 1;
            XsdModelGroup cur = groups.Get(top);
            int index = indexes.Get(top).Value;
            if (index >= cur.particles.Count)
            {
                groups.Remove(top);
                indexes.Remove(top);
                continue;
            }
            indexes.Set(top, (index + 1));
            IXsdTerm term = cur.particles.Get(index).term;
            if (term is XsdElementDecl decl)
                ret.Add(DisplayName(element, decl.name));
            else
                if (term is XsdModelGroup sub && seen.Add(sub))
                {
                    groups.Add(sub);
                    indexes.Add((0));
                }
        }
        return ret;
    }

    private static string GroupKindWord(XsdModelGroup group)
    {
        return (group.compositor) switch
        {
            XsdCompositor.Choice => "choice",
                XsdCompositor.All => "all group",
                _ => "sequence",
        };
    }

    /// <summary>Turn the findings for the children of an element into diagnostics.</summary>
    internal static List<XsdErrorCollector.Entry> CardinalityErrors(XsdSchema schema, IXdmNode element, XsdParticle? particle, List<IXdmNode> kids)
    {
        List<XsdErrorCollector.Entry> ret = new();
        List<CardDefect> defects = ExplainContent(schema, particle, kids);
        if (defects == null || defects.IsEmpty)
            return ret;
        string parent = DisplayName(element, XsdInstanceValidator.NameOf(element));
        string code = "cvc-complex-type.2.4";
        foreach (var defect in defects)
        {
            int line = 0;
            int col = 0;
            string path = "";
            string particleText = "";
            string message = "";
            List<XsdMessage> msgs = new();
            IXdmNode kid = defect.kid;
            switch (defect.kind)
            {
                case KindMissing:
                    line = element.Line;
                    col = element.Column;
                    path = XsdInstanceValidator.ElementPath(element);
                    message = "element " + JoinAlts(element, defect.alts, 6) + " is missing in " + parent;
                    if (defect.alts.IsNotEmpty && defect.alts.FirstOrNull .decl != null)
                        particleText = Clark(defect.alts.FirstOrNull .decl.name);
                    msgs = CardMessages(KindMissing, defect.alts);
                    break;
                case KindTooMany:
                    line = kid.Line;
                    col = kid.Column;
                    path = XsdInstanceValidator.ElementPath(kid);
                    particleText = Clark(XsdInstanceValidator.NameOf(kid));
                    if (defect.group != null)
                    {
                        List<string> names = GroupElementNames(element, defect.group.Group());
                        if (names.Count > 6)
                        {
                            names = new(names.SubList(0, 6));
                            names.Add("…");
                        }
                        message = "element " +
                            DisplayName(element, XsdInstanceValidator.NameOf(kid)) +
                            ": the " +
                            GroupKindWord(defect.group.Group()) +
                            " of " +
                            string.Join(", ", names) +
                            " occurs more often than allowed (maximum " +
                            defect.group.Particle().max +
                            ") in " +
                            parent;
                        msgs = Filter(defect.group.Group().msgs, KindTooMany);
                        break;
                    }
                    string limit = defect.prev.part != null &&
                        defect.prev.part.max != XsdConstants.Unbounded ? " (maximum " +
                        defect.prev.part.max +
                        ")" : "";
                    message = "element " +
                        DisplayName(element, XsdInstanceValidator.NameOf(kid)) +
                        " occurs more often than allowed" +
                        limit +
                        " in " +
                        parent;
                    msgs = CardMessages(KindTooMany, new(defect.prev));
                    break;
                case KindUnexpected:
                    line = kid.Line;
                    col = kid.Column;
                    path = XsdInstanceValidator.ElementPath(kid);
                    particleText = Clark(XsdInstanceValidator.NameOf(kid));
                    message = "element " + DisplayName(element, XsdInstanceValidator.NameOf(kid)) + " is not allowed in " + parent;
                    break;
                default:
                    line = kid.Line;
                    col = kid.Column;
                    path = XsdInstanceValidator.ElementPath(kid);
                    particleText = Clark(XsdInstanceValidator.NameOf(kid));
                    message = "element " +
                        DisplayName(element, XsdInstanceValidator.NameOf(kid)) +
                        " is not allowed at this position in " +
                        parent;
                    if (defect.alts != null && defect.alts.IsNotEmpty)
                        message += ", expected " + JoinAlts(element, defect.alts, 6);
                    break;
            }
            ret.Add(new XsdErrorCollector.Entry(new XsdError(line, col, code, message, "", path, defect.kind, particleText), msgs));
        }
        return ret;
    }
}
