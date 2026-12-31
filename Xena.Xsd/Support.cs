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
