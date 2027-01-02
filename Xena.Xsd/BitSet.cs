// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;

namespace Xena.Xsd;

/// <summary>
/// A growable set of non-negative ints, with the operations of Java's <c>java.util.BitSet</c> the validator uses. It stores only the
/// range between its lowest and highest bit: most sets of the content matcher hold one position anywhere in a list of any length.
/// </summary>
internal sealed class BitSet : IEquatable<BitSet>
{
    private ulong[] words;

    /// <summary>The index of the first stored word.</summary>
    private int first;

    public BitSet()
    {
        this.words = [];
    }

    private BitSet(ulong[] words, int first)
    {
        this.words = words;
        this.first = first;
    }

    /// <summary>The number of words an operation on the whole set passes.</summary>
    public int WordCount => this.words.Length;

    private void Ensure(int low, int high)
    {
        if (this.words.Length == 0)
        {
            this.words = new ulong[high - low + 1];
            this.first = low;
            return;
        }
        var end = this.first + this.words.Length;
        if (low >= this.first && high < end)
            return;
        // Growing by half of the size at least keeps a set that is filled one by one linear
        var spare = this.words.Length / 2 + 1;
        var newFirst = low < this.first ? Math.Max(0, Math.Min(low, this.first - spare)) : this.first;
        var newEnd = high >= end ? Math.Max(high + 1, end + spare) : end;
        var grown = new ulong[newEnd - newFirst];
        this.words.CopyTo(grown, this.first - newFirst);
        this.words = grown;
        this.first = newFirst;
    }

    /// <summary>A word by its index in the whole set.</summary>
    private ulong Word(int index) => index >= this.first && index - this.first < this.words.Length ? this.words[index - this.first] : 0;

    public bool Get(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return (Word(index >> 6) & (1UL << (index & 63))) != 0;
    }

    public void Set(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var w = index >> 6;
        Ensure(w, w);
        this.words[w - this.first] |= 1UL << (index & 63);
    }

    public void Clear(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var w = (index >> 6) - this.first;
        if (w >= 0 && w < this.words.Length)
            this.words[w] &= ~(1UL << (index & 63));
    }

    public bool IsEmpty => !this.words.AsSpan().ContainsAnyExcept(0UL);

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
        var w = (from >> 6) - this.first;
        var mask = ulong.MaxValue << (from & 63);
        if (w < 0)
        {
            w = 0;
            mask = ulong.MaxValue;
        }
        for (; w < this.words.Length; w++, mask = ulong.MaxValue)
        {
            var word = this.words[w] & mask;
            if (word != 0)
                return ((this.first + w) << 6) + BitOperations.TrailingZeroCount(word);
        }
        return -1;
    }

    /// <summary>Removes the bits of another set.</summary>
    public void AndNot(BitSet other)
    {
        var low = Math.Max(this.first, other.first);
        var end = Math.Min(this.first + this.words.Length, other.first + other.words.Length);
        for (var i = low; i < end; i++)
            this.words[i - this.first] &= ~other.words[i - other.first];
    }

    public void Or(BitSet other)
    {
        if (other.words.Length == 0)
            return;
        Ensure(other.first, other.first + other.words.Length - 1);
        var shift = other.first - this.first;
        for (var i = 0; i < other.words.Length; i++)
            this.words[shift + i] |= other.words[i];
    }

    public BitSet Clone() => new BitSet((ulong[])this.words.Clone(), this.first);

    public bool Equals(BitSet? other)
    {
        if (other is null)
            return false;
        var low = Math.Min(this.first, other.first);
        var end = Math.Max(this.first + this.words.Length, other.first + other.words.Length);
        for (var i = low; i < end; i++)
            if (Word(i) != other.Word(i))
                return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is BitSet other && Equals(other);

    public override int GetHashCode()
    {
        // Equal sets may store different ranges of empty words
        var h = new HashCode();
        for (var i = 0; i < this.words.Length; i++)
            if (this.words[i] != 0)
            {
                h.Add(this.first + i);
                h.Add(this.words[i]);
            }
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
