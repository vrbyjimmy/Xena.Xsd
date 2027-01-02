// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;

namespace Xena.Xsd;

/// <summary>A growable set of non-negative ints, with the operations of Java's <c>java.util.BitSet</c> the validator uses.</summary>
internal sealed class BitSet : IEquatable<BitSet>
{
    private ulong[] words;

    public BitSet()
    {
        this.words = new ulong[1];
    }

    private BitSet(ulong[] words)
    {
        this.words = words;
    }

    private void Ensure(int wordIndex)
    {
        if (wordIndex >= this.words.Length)
            Array.Resize(ref this.words, Math.Max(wordIndex + 1, this.words.Length * 2));
    }

    public bool Get(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var w = index >> 6;
        return w < this.words.Length && (this.words[w] & (1UL << (index & 63))) != 0;
    }

    public void Set(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var w = index >> 6;
        Ensure(w);
        this.words[w] |= 1UL << (index & 63);
    }

    public void Clear(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var w = index >> 6;
        if (w < this.words.Length)
            this.words[w] &= ~(1UL << (index & 63));
    }

    public bool IsEmpty => Array.TrueForAll(this.words, w => w == 0);

    public int Cardinality()
    {
        var ret = 0;
        foreach (var w in this.words)
            ret += BitOperations.PopCount(w);
        return ret;
    }

    /// <summary>The index of the first set bit at or after <paramref name="from"/>, or -1.</summary>
    public int NextSetBit(int from)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        var w = from >> 6;
        if (w >= this.words.Length)
            return -1;
        var word = this.words[w] & (ulong.MaxValue << (from & 63));
        while (true)
        {
            if (word != 0)
                return (w << 6) + BitOperations.TrailingZeroCount(word);
            if (++w == this.words.Length)
                return -1;
            word = this.words[w];
        }
    }

    /// <summary>Removes the bits of another set.</summary>
    public void AndNot(BitSet other)
    {
        for (int i = Math.Min(this.words.Length, other.words.Length) - 1; i >= 0; i--)
            this.words[i] &= ~other.words[i];
    }

    public void Or(BitSet other)
    {
        Ensure(other.words.Length - 1);
        for (var i = 0; i < other.words.Length; i++)
            this.words[i] |= other.words[i];
    }

    public BitSet Clone() => new BitSet((ulong[])this.words.Clone());

    public bool Equals(BitSet? other)
    {
        if (other is null)
            return false;
        var n = Math.Max(this.words.Length, other.words.Length);
        for (var i = 0; i < n; i++)
        {
            var a = i < this.words.Length ? this.words[i] : 0;
            var b = i < other.words.Length ? other.words[i] : 0;
            if (a != b)
                return false;
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is BitSet other && Equals(other);

    public override int GetHashCode()
    {
        var h = new HashCode();
        var last = this.words.Length - 1;
        while (last >= 0 && this.words[last] == 0)
            last--;
        for (var i = 0; i <= last; i++)
            h.Add(this.words[i]);
        return h.ToHashCode();
    }

    public override string ToString()
    {
        var parts = new List<string>();
        for (var i = NextSetBit(0); i >= 0; i = NextSetBit(i + 1))
            parts.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return "{" + string.Join(", ", parts) + "}";
    }
}
