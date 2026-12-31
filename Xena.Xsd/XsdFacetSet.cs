// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The constraining facets declared at one restriction step of a simple type
/// (go-xslt <code>facetSet</code>). A value object: .getClone() gives a
/// copy whose lists may be replaced, but not modified, independently.
/// </summary>
sealed class XsdFacetSet
{
    /// <summary>
    /// The compiled patterns, one group per restriction step: a value must match
    /// every group, and within a group one of its patterns.
    /// </summary>
    internal List<List<XsdPattern>> patterns = new();
    /// <summary>The source text of the patterns, group for group (kept with documentation only).</summary>
    internal List<List<string>> patternSrc = new();

    internal List<string> enumeration = new();
    /// <summary>
    /// The enumeration expanded against the facet element's own namespace
    /// bindings, in Clark form, one entry per enumeration entry. Read only for an
    /// xs:QName/xs:NOTATION-based type.
    /// </summary>
    internal List<string> enumQName = new();
    /// <summary>
    /// The namespaces in scope at each enumeration entry (an element of its own,
    /// XsdNodes.namespaceScopeOf, shared by the entries of one
    /// restriction that declare none themselves), one per entry: a QName in a
    /// list or union value is compared with them as an expanded name.
    /// </summary>
    internal List<IXdmNode> enumScope = new();
    internal bool hasEnum;

    internal int length;
    internal int minLength;
    internal int maxLength;
    internal bool hasLength;
    internal bool hasMinLength;
    internal bool hasMaxLength;

    internal string minIncl = "";
    internal string maxIncl = "";
    internal string minExcl = "";
    internal string maxExcl = "";
    internal bool hasMinIncl;
    internal bool hasMaxIncl;
    internal bool hasMinExcl;
    internal bool hasMaxExcl;

    internal int totalDigits;
    internal int fractionDigits;
    internal bool hasTotalDigits;
    internal bool hasFractionDigits;

    /// <summary>The declared whiteSpace value, empty if none.</summary>
    internal string whiteSpace = "";
    /// <summary>The declared explicitTimezone value (collapsed), empty if none.</summary>
    internal string explicitTZ = "";

    /// <summary>
    /// The facets declared with <code>fixed="true"</code> at this step (by facet
    /// element name); a restriction may not change a fixed facet's value.
    /// </summary>
    internal HashSet<string> @fixed = new();

    internal bool Any()
    {
        return HasConstrainingFacets || this.whiteSpace.Length != 0;
    }

    internal bool HasConstrainingFacets
    {
        get
        {
            return this.hasEnum ||
                this.hasLength ||
                this.hasMinLength ||
                this.hasMaxLength ||
                this.hasMinIncl ||
                this.hasMaxIncl ||
                this.hasMinExcl ||
                this.hasMaxExcl ||
                this.hasTotalDigits ||
                this.hasFractionDigits ||
                this.patterns.Count != 0 ||
                this.explicitTZ.Length != 0;
        }
    }

    internal XsdFacetSet Clone
    {
        get
        {
            XsdFacetSet ret = new XsdFacetSet();
            ret.patterns = this.patterns.Clone();
            ret.patternSrc = this.patternSrc.Clone();
            ret.enumeration = this.enumeration.Clone();
            ret.enumQName = this.enumQName.Clone();
            ret.enumScope = this.enumScope.Clone();
            ret.hasEnum = this.hasEnum;
            ret.length = this.length;
            ret.minLength = this.minLength;
            ret.maxLength = this.maxLength;
            ret.hasLength = this.hasLength;
            ret.hasMinLength = this.hasMinLength;
            ret.hasMaxLength = this.hasMaxLength;
            ret.minIncl = this.minIncl;
            ret.maxIncl = this.maxIncl;
            ret.minExcl = this.minExcl;
            ret.maxExcl = this.maxExcl;
            ret.hasMinIncl = this.hasMinIncl;
            ret.hasMaxIncl = this.hasMaxIncl;
            ret.hasMinExcl = this.hasMinExcl;
            ret.hasMaxExcl = this.hasMaxExcl;
            ret.totalDigits = this.totalDigits;
            ret.fractionDigits = this.fractionDigits;
            ret.hasTotalDigits = this.hasTotalDigits;
            ret.hasFractionDigits = this.hasFractionDigits;
            ret.whiteSpace = this.whiteSpace;
            ret.explicitTZ = this.explicitTZ;
            ret.@fixed = new HashSet<string>(this.@fixed);
            return ret;
        }
    }
}
