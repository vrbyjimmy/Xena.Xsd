// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A holder of a value set by a callee.</summary>
internal sealed class Wrapper<T>
{
    private T? value;

    public T? Get() => this.value;

    public bool IsNotSet => this.value is null;

    public void Set(T? newValue) => this.value = newValue;
}

/// <summary>An int read and written by several threads.</summary>
internal sealed class AtomicInteger
{
    private int value;

    public AtomicInteger(int value = 0) => this.value = value;

    public int Get() => Volatile.Read(ref this.value);

    public void Set(int newValue) => Volatile.Write(ref this.value, newValue);

    public int IncrementAndGet() => Interlocked.Increment(ref this.value);

    public int GetAndIncrement() => Interlocked.Increment(ref this.value) - 1;
}

/// <summary>True, false or not known.</summary>
internal enum ETriState
{
    True,
    False,
    Undefined,
}

/// <summary>The members of <see cref="ETriState"/>.</summary>
internal static class ETriStateExtensions
{
    extension(ETriState)
    {
        public static ETriState ValueOf(bool value) => value ? ETriState.True : ETriState.False;
    }

    extension(ETriState value)
    {
        public bool IsTrue => value == ETriState.True;

        public bool IsFalse => value == ETriState.False;

        public bool IsKnown => value != ETriState.Undefined;

        public bool IsUnknown => value == ETriState.Undefined;
    }
}

/// <summary>The version numbers of XsdVersion.</summary>
internal static class XsdVersionExtensions
{
    extension(XsdVersion version)
    {
        /// <summary>Gets the version number, "1.0" or "1.1".</summary>
        public string ID => version == XsdVersion.V11 ? "1.1" : "1.0";
    }
}

/// <summary>Equality by content of the lists of a record, as Java records compare their List components.</summary>
internal static class ContentEquality
{
    /// <summary>Whether two values are equal, lists item by item (nested lists too).</summary>
    public static bool Equal(object? a, object? b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a is null || b is null)
            return false;
        if (a is System.Collections.IList la && b is System.Collections.IList lb)
        {
            if (la.Count != lb.Count)
                return false;
            for (var i = 0; i < la.Count; i++)
                if (!Equal(la[i], lb[i]))
                    return false;
            return true;
        }

        return a.Equals(b);
    }

    /// <summary>The hash code matching .Equal.</summary>
    public static int Hash(object? value)
    {
        if (value is null)
            return 0;
        if (value is System.Collections.IList list)
        {
            var h = 1;
            foreach (var item in list)
                h = unchecked((31 * h) + Hash(item));
            return h;
        }

        return value.GetHashCode();
    }
}
