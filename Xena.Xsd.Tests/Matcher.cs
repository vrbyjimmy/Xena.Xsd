// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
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
        this.hitEnd = false;
        return this.Match(this.root, 0, p => p == this.input.Length);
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
