// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The errors of a collecting instance validation (go-xslt <code>collector</code>
/// in <code>collect.go</code>). It lives in the XsdValidationRun; the
/// in-place path of the bridge has none and stops at the first error, so the
/// verdict is identical either way - only more of the document is looked at
/// once it is known to be invalid.
/// </summary>
sealed class XsdErrorCollector
{
    /// <summary>An error with the msg:message entries its wording is chosen from.</summary>
    internal sealed record Entry(XsdError Error, List<XsdMessage> Messages)
    {}

    /// <summary>
    /// Unwinds validation once MaxErrors errors are collected (go-xslt
    /// <code>errStopped</code>). Neither an invalid nor an unsupported verdict, so
    /// no handler of those sees it.
    /// </summary>
    internal sealed class Stopped : Exception
    {
        internal Stopped()
            : base("xsd: error limit reached", null, false, false)
        {
        }
    }

    /// <summary>
    /// Thrown by the content-model check after it has recorded the content-model
    /// errors itself; the caller may still assess the declared children and the
    /// element's assertions (go-xslt <code>errModelMismatch</code>).
    /// </summary>
    internal sealed class ModelMismatch : Exception
    {
        internal ModelMismatch()
            : base("xsd: content model mismatch recorded", null, false, false)
        {
        }
    }

    private readonly List<Entry> entries = new();
    private readonly int max;

    internal XsdErrorCollector(int max)
    {
        this.max = max;
    }

    /// <summary>Record an error.</summary>
    internal void Add(Entry entry)
    {
        this.entries.Add(entry);
        if (this.max > 0 && this.entries.Count >= this.max)
            throw new Stopped();
    }

    internal int Size()
    {
        return this.entries.Count;
    }

    /// <summary>Withdraw the errors recorded after a .size() reading.</summary>
    internal void Truncate(int size)
    {
        while (this.entries.Count > size)
            this.entries.RemoveLast();
    }


    internal List<XsdError> GetSorted(string language)
    {
        List<XsdError> ret = new(this.entries.Count);
        foreach (var entry in this.entries)
            ret.Add(XsdMessages.PickMessage(entry.Error(), entry.Messages, language));
        ret.Sort(Comparison.ComparingInt(XsdError.line).ThenComparingInt(XsdError.column));
        return ret;
    }
}
