// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using System.Text;

namespace Xena.Xsd.Tests.Conformance;

/// <summary>The outcome of a run of the suite for one version (phoxtrot XsdRunResult).</summary>
internal sealed class XsdRunResult(XsdVersion version, List<XsdSetResult> sets)
{
    public XsdVersion Version { get; } = version;

    public List<XsdSetResult> Sets { get; } = sets;

    public int Pass => this.Sets.Sum(s => s.Pass);

    public int Fail => this.Sets.Sum(s => s.FailNames.Count);

    public int Unsupported => this.Sets.Sum(s => s.UnsupportedLines.Count);

    public int Queried => this.Sets.Sum(s => s.Queried);

    /// <summary>The cases that count: passed, failed and unsupported.</summary>
    public int Applicable => this.Pass + this.Fail + this.Unsupported;

    public List<string> FailNames => [.. this.Sets.SelectMany(s => s.FailNames)];

    public List<string> LoadErrors => [.. this.Sets.Where(s => s.LoadError != null).Select(s => s.Href + ": " + s.LoadError)];

    public string Summary
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"XSD {this.Version.ID}: {this.Pass} of {this.Applicable} applicable cases pass, {this.Fail} fail, {this.Unsupported} unsupported");
            sb.Append(CultureInfo.InvariantCulture, $" ({this.Queried} queried by the W3C, not counted)");
            var skips = this.Sets.SelectMany(s => s.Skips).GroupBy(p => p.Key).OrderBy(g => g.Key, StringComparer.Ordinal);
            foreach (var skip in skips)
                sb.Append(CultureInfo.InvariantCulture, $"; skipped {skip.Key}: {skip.Sum(p => p.Value)}");
            return sb.ToString();
        }
    }
}
