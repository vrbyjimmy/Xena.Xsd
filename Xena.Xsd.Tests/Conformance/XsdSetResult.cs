// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>The outcome of the tests of one test set (phoxtrot XsdSetResult).</summary>
internal sealed class XsdSetResult(string href)
{
    public string Href { get; } = href;

    public int Pass { get; private set; }

    public int Queried { get; private set; }

    public string? LoadError { get; set; }

    public List<string> FailNames { get; } = [];

    public List<string> FailLines { get; } = [];

    public List<string> UnsupportedLines { get; } = [];

    public Dictionary<string, int> Skips { get; } = [];

    public void AddPass() => this.Pass++;

    public void AddQueried() => this.Queried++;

    public void AddFail(string name, string line)
    {
        this.FailNames.Add(name);
        this.FailLines.Add(line);
    }

    public void AddUnsupported(string line) => this.UnsupportedLines.Add(line);

    public void AddSkip(string reason) => this.Skips[reason] = this.Skips.GetValueOrDefault(reason) + 1;
}
