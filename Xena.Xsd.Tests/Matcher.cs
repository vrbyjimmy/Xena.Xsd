// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Collections;
using System.Text;

namespace Xena.Xsd.Tests;

/// <summary>The matcher of an input (java.util.regex.Matcher), made by <see cref="Pattern.Matcher(string)"/>.</summary>
public sealed class Matcher
{
    private readonly Pattern.Node root;
    private readonly int[] input;
    private bool hitEnd;

    internal Matcher(Pattern.Node root, string input)
        : this(root, CodePoints(input))
    {
    }

    internal Matcher(Pattern.Node root, int[] input)
    {
        this.root = root;
        this.input = input;
    }

    /// <summary>Gets whether the whole input matches.</summary>
    /// <returns>Whether it does.</returns>
    public bool Matches()
    {
        // The set of the end positions of all paths, not backtracking: polynomial in the input and the pattern, also for nested
        // repetitions that may match nothing, and every path is tried, so hitEnd is as after Java's search that failed
        this.hitEnd = false;
        var start = new BitArray(this.input.Length + 1);
        start[0] = true;
        return this.Ends(this.root, start)[this.input.Length];
    }

    /// <summary>Gets whether the last match attempt read past the end of the input.</summary>
    /// <returns>Whether it did.</returns>
    public bool HitEnd() => this.hitEnd;

    internal int MatchAt(int start)
    {
        var end = -1;
        this.Match(this.root, start, p =>
        {
            end = p;
            return true;
        });
        return end;
    }

    internal static int[] CodePoints(string s)
    {
        var ret = new List<int>(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                ret.Add(char.ConvertToUtf32(s[i], s[i + 1]));
                i++;
            }
            else
            {
                ret.Add(s[i]);
            }
        }

        return [.. ret];
    }

    internal static string Text(int[] cps, int from, int to)
    {
        var sb = new StringBuilder();
        for (var i = from; i < to; i++)
            sb.Append(char.ConvertFromUtf32(cps[i] is >= 0xD800 and <= 0xDFFF ? 0xFFFD : cps[i]));
        return sb.ToString();
    }

    private bool Match(Pattern.Node node, int pos, Func<int, bool> next)
    {
        switch (node)
        {
            case Pattern.Seq seq:
                return this.MatchSeq(seq.Items, 0, pos, next);
            case Pattern.Alt alt:
                foreach (var branch in alt.Branches)
                    if (this.Match(branch, pos, next))
                        return true;
                return false;
            case Pattern.Repeat rep:
                return this.MatchRepeat(rep, 0, pos, -1, next);
            case Pattern.CharTest test:
                if (pos >= this.input.Length)
                {
                    this.hitEnd = true;
                    return false;
                }

                return test.Test(this.input[pos]) && next(pos + 1);
            default:
                throw new InvalidOperationException();
        }
    }

    private BitArray Ends(Pattern.Node node, BitArray starts)
    {
        switch (node)
        {
            case Pattern.Seq seq:
                var current = starts;
                foreach (var item in seq.Items)
                    current = this.Ends(item, current);
                return current;
            case Pattern.Alt alt:
                var union = new BitArray(starts.Length);
                foreach (var branch in alt.Branches)
                    union.Or(this.Ends(branch, starts));
                return union;
            case Pattern.Repeat rep:
                var reached = starts;
                for (var i = 0; i < rep.Min; i++)
                    reached = this.Ends(rep.Item, reached);
                var all = new BitArray(reached);
                var frontier = reached;
                for (var count = rep.Min; count < rep.Max && HasAny(frontier); count++)
                {
                    var next = new BitArray(this.Ends(rep.Item, frontier));
                    // Only positions not reached yet go on: more iterations from them add nothing new
                    next.And(new BitArray(all).Not());
                    all.Or(next);
                    frontier = next;
                }

                return all;
            case Pattern.CharTest test:
                var ret = new BitArray(starts.Length);
                for (var pos = 0; pos < starts.Length; pos++)
                {
                    if (!starts[pos])
                        continue;
                    if (pos >= this.input.Length)
                        this.hitEnd = true;
                    else if (test.Test(this.input[pos]))
                        ret[pos + 1] = true;
                }

                return ret;
            default:
                throw new InvalidOperationException();
        }
    }

    private static bool HasAny(BitArray bits)
    {
        for (var i = 0; i < bits.Length; i++)
            if (bits[i])
                return true;
        return false;
    }

    private bool MatchSeq(List<Pattern.Node> items, int index, int pos, Func<int, bool> next) =>
        index == items.Count ? next(pos) : this.Match(items[index], pos, p => this.MatchSeq(items, index + 1, p, next));

    private bool MatchRepeat(Pattern.Repeat rep, int count, int pos, int lastPos, Func<int, bool> next)
    {
        if (count < rep.Max && (pos != lastPos || count < rep.Min) &&
            this.Match(rep.Item, pos, p => this.MatchRepeat(rep, count + 1, p, pos, next)))
            return true;
        return count >= rep.Min && next(pos);
    }
}
