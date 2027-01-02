// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

[TestClass]
public sealed class BitSetTest
{
    /// <summary>Random operations give the same as on a set of ints, wherever the stored range begins.</summary>
    [TestMethod]
    public void TestSameAsSetOfInts()
    {
        Random random = new(1);
        for (int run = 0; run < 2_000; run++)
        {
            int from = random.Next(0, 3) * random.Next(0, 5_000);
            (BitSet Bits, SortedSet<int> Ints)[] sets = [(new(), new()), (new(), new()), (new(), new())];
            for (int step = 0; step < 40; step++)
            {
                int target = random.Next(sets.Length);
                var (bits, ints) = sets[target];
                var (otherBits, otherInts) = sets[random.Next(sets.Length)];
                int index = Math.Max(0, from + random.Next(-300, 300));
                switch (random.Next(7))
                {
                    case 0:
                        bits.Clear(index);
                        ints.Remove(index);
                        break;
                    case 1:
                        bits.Or(otherBits);
                        ints.UnionWith(otherInts.ToArray());
                        break;
                    case 2:
                        bits.AndNot(otherBits);
                        ints.ExceptWith(otherInts.ToArray());
                        break;
                    case 3:
                        sets[target] = (otherBits.Clone(), new(otherInts));
                        break;
                    default:
                        bits.Set(index);
                        ints.Add(index);
                        break;
                }

                foreach (var (b, i) in sets)
                {
                    Assert.AreEqual("{" + string.Join(", ", i) + "}", b.ToString());
                    Assert.AreEqual(i.Count, b.Cardinality());
                    Assert.AreEqual(i.Count == 0, b.IsEmpty);
                    Assert.AreEqual(i.Contains(index), b.Get(index));
                    Assert.AreEqual(i.Where(x => x >= index).DefaultIfEmpty(-1).First(), b.NextSetBit(index));
                    Assert.AreEqual(i.SetEquals(sets[0].Ints), b.Equals(sets[0].Bits));
                    if (b.Equals(sets[0].Bits))
                        Assert.AreEqual(sets[0].Bits.GetHashCode(), b.GetHashCode());
                }
            }
        }
    }

    [TestMethod]
    public void TestOnePositionIsSmall()
    {
        BitSet set = new();
        set.Set(10_000_000);

        Assert.AreEqual(1, set.WordCount);
    }
}
