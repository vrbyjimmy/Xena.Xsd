// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>The collection operations of the Java sources the port keeps their shape for.</summary>
internal static class JavaCollections
{
    extension<T>(List<T> list)
    {
        /// <summary>The first element, or the default if the list is empty.</summary>
        public T? FirstOrNull() => list.Count == 0 ? default : list[0];

        /// <summary>The last element, or the default if the list is empty.</summary>
        public T? LastOrNull() => list.Count == 0 ? default : list[^1];

        /// <summary>A shallow copy.</summary>
        public List<T> Clone() => new(list);

        /// <summary>A copy of the elements from <paramref name="from"/> (inclusive) to <paramref name="to"/> (exclusive).</summary>
        public List<T> SubList(int from, int to) => list.GetRange(from, to - from);

        /// <summary>Replace an element, returning the old one.</summary>
        public T Set(int index, T value)
        {
            var old = list[index];
            list[index] = value;
            return old;
        }

        /// <summary>Remove and return the last element.</summary>
        public T RemoveLast()
        {
            var ret = list[^1];
            list.RemoveAt(list.Count - 1);
            return ret;
        }
    }

    extension<TKey, TValue>(IDictionary<TKey, TValue> map)
        where TKey : notnull
    {
        /// <summary>The value of a key, computed and added if the key is absent.</summary>
        public TValue ComputeIfAbsent(TKey key, Func<TKey, TValue> factory)
        {
            if (!map.TryGetValue(key, out var v))
            {
                v = factory(key);
                map.Add(key, v);
            }
            return v;
        }

        /// <summary>The keys.</summary>
        public ICollection<TKey> KeySet() => map.Keys;
    }
}

/// <summary>The lookups of Java maps of objects: an absent key gives null.</summary>
internal static class JavaReferenceMaps
{
    extension<TKey, TValue>(IDictionary<TKey, TValue> map)
        where TKey : notnull
        where TValue : class?
    {
        /// <summary>The value of a key, or null if the key is absent.</summary>
        public TValue? Get(TKey key) => map.TryGetValue(key, out var v) ? v : null;

        /// <summary>Add the value if the key is absent; returns the value that was there before, or null.</summary>
        public TValue? PutIfAbsent(TKey key, TValue value)
        {
            if (map.TryGetValue(key, out var v))
                return v;
            map.Add(key, value);
            return null;
        }
    }
}

/// <summary>The lookups of Java maps of boxed values (Integer, Boolean...): an absent key gives null, never 0 or false.</summary>
internal static class JavaValueMaps
{
    extension<TKey, TValue>(IDictionary<TKey, TValue> map)
        where TKey : notnull
        where TValue : struct
    {
        /// <summary>The value of a key, or null if the key is absent.</summary>
        public TValue? Get(TKey key) => map.TryGetValue(key, out var v) ? v : null;

        /// <summary>Add the value if the key is absent; returns the value that was there before, or null.</summary>
        public TValue? PutIfAbsent(TKey key, TValue value)
        {
            if (map.TryGetValue(key, out var v))
                return v;
            map.Add(key, value);
            return null;
        }
    }
}
