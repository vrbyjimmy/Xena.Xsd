// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A sequence, choice or all group - go-xslt <code>modelGroup</code>.</summary>
sealed class XsdModelGroup : IXsdTerm
{
    internal XsdCompositor compositor = XsdCompositor.Sequence;
    internal List<XsdParticle> particles = new();
    /// <summary>The group's msg:message entries: own wording for a cardinality error of its members.</summary>
    internal List<XsdMessage> msgs = new();

    internal XsdModelGroup()
    {}

    internal XsdModelGroup(XsdCompositor compositor)
    {
        this.compositor = compositor;
    }

    /// <summary>Copy every field of another group into this one (Go <code>*g = *o</code>).</summary>
    internal void AssignFrom(XsdModelGroup other)
    {
        this.compositor = other.compositor;
        this.particles = other.particles;
        this.msgs = other.msgs;
    }


    internal XsdModelGroup ShallowCopy
    {
        get
        {
            XsdModelGroup ret = new XsdModelGroup();
            ret.AssignFrom(this);
            return ret;
        }
    }


    internal static XsdModelGroup AbsentGroup()
    {
        XsdModelGroup ret = new XsdModelGroup(XsdCompositor.Sequence);
        XsdWildcard wc = new XsdWildcard();
        wc.nsMode = XsdWildcard.NsAny;
        wc.process = XsdWildcard.ProcessSkip;
        ret.particles.Add(new XsdParticle(0, XsdConstants.Unbounded, wc));
        return ret;
    }

    public override string ToString()
    {
        return "XsdModelGroup[" + this.compositor.ID + " " + this.particles.Count + "]";
    }
}
