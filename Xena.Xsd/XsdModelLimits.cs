// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// Bounds of the walks over content models (phase V4). go-xslt recurses over
/// the particle tree on a growable stack; Java does not have one, so every
/// recursive walk over a content model counts its depth and gives up with
/// XsdUnsupportedException beyond .MAX_DEPTH. No real schema
/// nests particles that deeply.
/// </summary>
sealed class XsdModelLimits
{
    /// <summary>Maximum nesting of particles in one recursive walk.</summary>
    internal const int MaxDepth = 250;

    /// <summary>Saturation value for occurrence arithmetic (far above any clamped int).</summary>
    internal static readonly long Huge = 1L << 60;

    private static readonly XsdModelLimits Instance = new XsdModelLimits();

    private XsdModelLimits()
    {}


    internal static XsdUnsupportedException TooDeep()
    {
        return new XsdUnsupportedException("content models are nested deeper than " + MaxDepth + " levels");
    }

    /// <summary>Check a recursion depth.</summary>
    internal static void CheckDepth(int depth)
    {
        if (depth > MaxDepth)
            throw TooDeep();
    }

    /// <summary>Saturating addition of two non-negative occurrence counts.</summary>
    internal static long Add(long n1, long n2)
    {
        return Math.Min(Huge, n1 + n2);
    }

    /// <summary>Saturating multiplication of two non-negative occurrence counts.</summary>
    internal static long Mul(long n1, long n2)
    {
        if (n1 == 0 || n2 == 0)
            return 0;
        if (n1 > Huge / n2)
            return Huge;
        return Math.Min(Huge, n1 * n2);
    }
}
