// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;

namespace Xena.Xsd;

/// <summary>
/// A term with occurrence bounds - go-xslt <code>particle</code>.
/// .m_nMax is XsdConstants.UNBOUNDED for
/// <code>maxOccurs="unbounded"</code>.
/// </summary>
sealed class XsdParticle
{
    internal int min;
    internal int max;
    internal IXsdTerm term;
    /// <summary>
    /// The annotation of an xs:element particle (with documentation only),
    /// <code>null</code> when there is none.
    /// </summary>
    internal List<XsdDocumentation>? docs;
    /// <summary>
    /// <code>true</code> if the particle is written as
    /// <code>xs:group ref="..."</code> (see
    /// XsdComponentChecks.isEmptyContentType).
    /// </summary>
    internal bool groupRef;
    /// <summary>
    /// Memo of the content-model determinism check (phase V4): 0 not yet
    /// computed, 1 deterministic, 2 not. A compiled particle is shared by every
    /// concurrent validation of its schema, hence atomic.
    /// </summary>
    internal readonly AtomicInteger det = new AtomicInteger(0);

    internal XsdParticle(int min, int max, IXsdTerm term)
    {
        this.min = min;
        this.max = max;
        this.term = term;
    }

    public override string ToString()
    {
        return "XsdParticle[" +
            this.min +
            ".." +
            (this.max == XsdConstants.Unbounded ? "unbounded" : max.ToString(CultureInfo.InvariantCulture)) +
            " " +
            this.term +
            "]";
    }
}
