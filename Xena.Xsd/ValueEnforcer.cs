// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>Argument checks that return the checked value.</summary>
internal static class ValueEnforcer
{
    public static T NotNull<T>(T? value, string name)
        where T : class
    {
        return value ?? throw new ArgumentNullException(name);
    }

    public static int IsGE0(int value, string name)
    {
        return value >= 0 ? value : throw new ArgumentOutOfRangeException(name, value, name + " must be >= 0");
    }
}
