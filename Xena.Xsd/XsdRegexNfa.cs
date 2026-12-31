// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Regex;

namespace Xena.Xsd;

/// <summary>
/// The matcher of an XSD pattern: a Thompson automaton of the pattern, simulated over the code points of the value (time linear in
/// the value and the automaton, memory linear in the automaton), whatever the nesting of its quantifiers - where the backtracking
/// engine of .NET can take exponential time and its engine without backtracking can need an automaton of many megabytes. A counted
/// quantifier is unrolled. Each atom (a character, an escape, a class) is the XPath translation of its own text, asked one code point
/// at a time, so the classes read as the XPath regular expressions read them.
/// </summary>
internal sealed class XsdRegexNfa
{
    /// <summary>The most states an automaton may have; a larger one (a large counted quantifier) has no verdict.</summary>
    internal const int MaxStates = 1_000_000;

    private const int KindAtom = 0;
    private const int KindSplit = 1;
    private const int KindMatch = 2;

    private readonly List<int> kinds = [];
    private readonly List<int> outs1 = [];
    private readonly List<int> outs2 = [];
    private readonly List<Atom> atoms = [];
    private readonly int[] codePoints;
    private readonly bool xsd11;
    private int pos;
    private int start;

    // The frozen automaton
    private int[] kind = [];
    private int[] out1 = [];
    private int[] out2 = [];
    private Atom[] atomOf = [];

    private XsdRegexNfa(string pattern, bool xsd11)
    {
        this.codePoints = Arith.GetCodePoints(pattern);
        this.xsd11 = xsd11;
    }

    /// <summary>Compiles a pattern that passed the grammar check (with the XSD adjustments of the anchors and blocks made).</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="xsd11">Whether the classes are read as XSD 1.1 reads them.</param>
    /// <returns>The automaton.</returns>
    /// <exception cref="XPathException">An atom cannot be translated.</exception>
    /// <exception cref="XsdUnsupportedException">The automaton would be larger than <see cref="MaxStates"/>.</exception>
    public static XsdRegexNfa Compile(string pattern, bool xsd11)
    {
        var ret = new XsdRegexNfa(pattern, xsd11);
        var node = ret.ParseAlternation();
        if (ret.pos != ret.codePoints.Length)
            throw XPathException.Of("FORX0002", "Unexpected ')' in the pattern");
        var match = ret.NewState(KindMatch, -1, -1, null);
        var fragment = ret.Build(node);
        ret.Patch(fragment.Outs, match);
        ret.start = fragment.Start;
        ret.kind = [.. ret.kinds];
        ret.out1 = [.. ret.outs1];
        ret.out2 = [.. ret.outs2];
        ret.atomOf = new Atom[ret.kind.Length];
        for (var i = 0; i < ret.kind.Length; i++)
        {
            if (ret.kind[i] == KindAtom)
                ret.atomOf[i] = ret.atoms[ret.out2[i]];
        }

        return ret;
    }

    /// <summary>Whether the whole value matches.</summary>
    /// <param name="value">The value.</param>
    /// <returns><c>true</c> if it does.</returns>
    public bool Matches(string value)
    {
        var n = this.kind.Length;
        var current = new int[n];
        var next = new int[n];
        var mark = new int[n];
        var stack = new int[n];
        var generation = 1;
        var count = this.Closure(this.start, current, 0, mark, generation, stack);
        var i = 0;
        while (i < value.Length && count > 0)
        {
            int cp;
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                cp = char.ConvertToUtf32(value[i], value[i + 1]);
                i += 2;
            }
            else
            {
                cp = value[i];
                i++;
            }

            generation++;
            var nextCount = 0;
            for (var k = 0; k < count; k++)
            {
                var s = current[k];
                if (this.kind[s] == KindAtom && this.atomOf[s].Test(cp))
                    nextCount = this.Closure(this.out1[s], next, nextCount, mark, generation, stack);
            }

            (current, next) = (next, current);
            count = nextCount;
        }

        if (i < value.Length)
            return false;
        for (var k = 0; k < count; k++)
        {
            if (this.kind[current[k]] == KindMatch)
                return true;
        }

        return false;
    }

    /// <summary>Adds the states reached from a state without reading (through splits) to a list, each once per generation.</summary>
    private int Closure(int state, int[] list, int count, int[] mark, int generation, int[] stack)
    {
        var top = 0;
        stack[top++] = state;
        while (top > 0)
        {
            var s = stack[--top];
            if (s < 0 || mark[s] == generation)
                continue;
            mark[s] = generation;
            if (this.kind[s] == KindSplit)
            {
                // The second first, so the first is taken first (the order does not change the verdict)
                stack[top++] = this.out2[s];
                stack[top++] = this.out1[s];
            }
            else
            {
                list[count++] = s;
            }
        }

        return count;
    }

    private int NewState(int kindValue, int first, int second, Atom? atom)
    {
        if (this.kinds.Count >= MaxStates)
            throw new XsdUnsupportedException("Not supported: the pattern needs an automaton of more than " + MaxStates + " states");
        this.kinds.Add(kindValue);
        this.outs1.Add(first);
        if (atom != null)
        {
            this.outs2.Add(this.atoms.Count);
            this.atoms.Add(atom);
        }
        else
        {
            this.outs2.Add(second);
        }

        return this.kinds.Count - 1;
    }

    // An out of a state still to be joined: the state and the slot (1 or 2)
    private void Patch(List<(int State, int Slot)> outs, int target)
    {
        foreach (var (state, slot) in outs)
        {
            if (slot == 1)
                this.outs1[state] = target;
            else
                this.outs2[state] = target;
        }
    }

    private Fragment Build(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node)
        {
            case AtomNode a:
            {
                var s = this.NewState(KindAtom, -1, -1, a.Atom);
                return new Fragment(s, [(s, 1)]);
            }
            case SeqNode seq:
            {
                if (seq.Items.Count == 0)
                {
                    // Matches nothing: a split with both ways to what follows
                    var e = this.NewState(KindSplit, -1, -1, null);
                    return new Fragment(e, [(e, 1), (e, 2)]);
                }

                var first = this.Build(seq.Items[0]);
                var outs = first.Outs;
                for (var i = 1; i < seq.Items.Count; i++)
                {
                    var f = this.Build(seq.Items[i]);
                    this.Patch(outs, f.Start);
                    outs = f.Outs;
                }

                return new Fragment(first.Start, outs);
            }
            case AltNode alt:
            {
                var f = this.Build(alt.Branches[0]);
                for (var i = 1; i < alt.Branches.Count; i++)
                {
                    var g = this.Build(alt.Branches[i]);
                    var split = this.NewState(KindSplit, f.Start, g.Start, null);
                    f = new Fragment(split, [.. f.Outs, .. g.Outs]);
                }

                return f;
            }
            case RepeatNode rep:
                return this.BuildRepeat(rep);
            default:
                throw new InvalidOperationException();
        }
    }

    private Fragment BuildRepeat(RepeatNode rep)
    {
        // The required copies
        Fragment? ret = null;
        for (var i = 0; i < rep.Min; i++)
            ret = this.Append(ret, this.Build(rep.Item));
        if (rep.Max == int.MaxValue)
        {
            // A loop: split into the item (back to the split) or on
            var f = this.Build(rep.Item);
            var split = this.NewState(KindSplit, f.Start, -1, null);
            this.Patch(f.Outs, split);
            return this.Append(ret, new Fragment(split, [(split, 2)]));
        }

        // The optional copies, each only after the one before it
        List<(int State, int Slot)> skips = [];
        Fragment? optional = null;
        for (var i = rep.Min; i < rep.Max; i++)
        {
            var f = this.Build(rep.Item);
            var split = this.NewState(KindSplit, f.Start, -1, null);
            if (optional == null)
            {
                optional = new Fragment(split, f.Outs);
            }
            else
            {
                this.Patch(optional.Outs, split);
                optional = new Fragment(optional.Start, f.Outs);
            }

            skips.Add((split, 2));
        }

        if (optional == null)
        {
            return ret ?? this.Build(new SeqNode([]));
        }

        return this.Append(ret, new Fragment(optional.Start, [.. optional.Outs, .. skips]));
    }

    private Fragment Append(Fragment? first, Fragment second)
    {
        if (first == null)
            return second;
        this.Patch(first.Outs, second.Start);
        return new Fragment(first.Start, second.Outs);
    }

    private int Peek => this.pos < this.codePoints.Length ? this.codePoints[this.pos] : -1;

    private Node ParseAlternation()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<Node> branches = [this.ParseSequence()];
        while (this.Peek == '|')
        {
            this.pos++;
            branches.Add(this.ParseSequence());
        }

        return branches.Count == 1 ? branches[0] : new AltNode(branches);
    }

    private SeqNode ParseSequence()
    {
        List<Node> items = [];
        while (this.Peek is not (-1 or '|' or ')'))
            items.Add(this.ParseQuantifiers(this.ParseAtom()));
        return new SeqNode(items);
    }

    private Node ParseQuantifiers(Node atom)
    {
        while (true)
        {
            switch (this.Peek)
            {
                case '?':
                    this.pos++;
                    atom = new RepeatNode(atom, 0, 1);
                    break;
                case '*':
                    this.pos++;
                    atom = new RepeatNode(atom, 0, int.MaxValue);
                    break;
                case '+':
                    this.pos++;
                    atom = new RepeatNode(atom, 1, int.MaxValue);
                    break;
                case '{':
                    this.pos++;
                    var min = this.ParseCount();
                    var max = min;
                    if (this.Peek == ',')
                    {
                        this.pos++;
                        max = this.Peek == '}' ? int.MaxValue : this.ParseCount();
                    }

                    // The '}'
                    this.pos++;
                    atom = new RepeatNode(atom, min, max);
                    break;
                default:
                    return atom;
            }
        }
    }

    private int ParseCount()
    {
        long value = 0;
        while (this.Peek is >= '0' and <= '9')
        {
            value = Math.Min((value * 10) + (this.codePoints[this.pos] - '0'), int.MaxValue - 1);
            this.pos++;
        }

        // Unrolled: a count past the states the automaton may have has no verdict
        if (value > MaxStates)
            throw new XsdUnsupportedException("Not supported: the pattern has a count of " + value + ", more than " + MaxStates);
        return (int)value;
    }

    private Node ParseAtom()
    {
        var from = this.pos;
        var c = this.codePoints[this.pos];
        if (c == '(')
        {
            this.pos++;
            var inner = this.ParseAlternation();
            if (this.Peek != ')')
                throw XPathException.Of("FORX0002", "Missing ')' in the pattern");
            this.pos++;
            return inner;
        }

        if (c == '[')
        {
            var depth = 0;
            while (this.pos < this.codePoints.Length)
            {
                var d = this.codePoints[this.pos];
                if (d == '\\')
                {
                    this.SkipEscape();
                    continue;
                }

                this.pos++;
                if (d == '[')
                {
                    depth++;
                }
                else if (d == ']')
                {
                    depth--;
                    if (depth == 0)
                        break;
                }
            }
        }
        else if (c == '\\')
        {
            this.SkipEscape();
        }
        else
        {
            this.pos++;
        }

        return new AtomNode(new Atom(Arith.FromCodePoints(this.codePoints, from, this.pos - from), this.xsd11));
    }

    // A '\' and what it escapes: one character, or a \p{...} / \P{...}
    private void SkipEscape()
    {
        this.pos++;
        if (this.pos >= this.codePoints.Length)
            return;
        var e = this.codePoints[this.pos];
        this.pos++;
        if ((e == 'p' || e == 'P') && this.Peek == '{')
        {
            while (this.pos < this.codePoints.Length && this.codePoints[this.pos] != '}')
                this.pos++;
            this.pos++;
        }
    }

    /// <summary>An atom of the pattern: the code points its XPath translation matches, the ASCII ones kept as asked.</summary>
    private sealed class Atom
    {
        private readonly System.Text.RegularExpressions.Regex regex;

        // 0: not asked yet, 1: matches, 2: does not; a race writes the same value
        private readonly byte[] ascii = new byte[128];

        public Atom(string text, bool xsd11)
        {
            this.regex = XPathRegex.Compile(text, "", xsd11).Pattern;
        }

        public bool Test(int cp)
        {
            if (cp < 128)
            {
                var known = this.ascii[cp];
                if (known != 0)
                    return known == 1;
                var ret = this.TestImpl(cp);
                this.ascii[cp] = ret ? (byte)1 : (byte)2;
                return ret;
            }

            return this.TestImpl(cp);
        }

        private bool TestImpl(int cp)
        {
            var text = cp is >= 0xD800 and <= 0xDFFF || cp > 0x10FFFF ? ((char)cp).ToString() : char.ConvertFromUtf32(cp);
            var m = this.regex.Match(text);
            return m.Success && m.Index == 0 && m.Length == text.Length;
        }
    }

    private abstract class Node
    {
    }

    private sealed class AtomNode(Atom atom) : Node
    {
        public Atom Atom { get; } = atom;
    }

    private sealed class SeqNode(List<Node> items) : Node
    {
        public List<Node> Items { get; } = items;
    }

    private sealed class AltNode(List<Node> branches) : Node
    {
        public List<Node> Branches { get; } = branches;
    }

    private sealed class RepeatNode(Node item, int min, int max) : Node
    {
        public Node Item { get; } = item;

        public int Min { get; } = min;

        public int Max { get; } = max;
    }

    private sealed record Fragment(int Start, List<(int State, int Slot)> Outs);
}
