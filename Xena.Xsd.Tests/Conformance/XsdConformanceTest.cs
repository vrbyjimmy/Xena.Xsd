// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>
/// The W3C XML Schema test suite (xsdtests) for XSD 1.0 and 1.1 (phoxtrot XsdNativeIT): every case the suite applies to the version is
/// run, none may be unsupported, and every failing case must be named with its reason in <c>xsd-accepted-failures.md</c>. The fail
/// lines of a run are written to <c>xsd-fails-1.0.txt</c> / <c>xsd-fails-1.1.txt</c> in the output folder of the tests.
/// </summary>
[TestClass]
public sealed class XsdConformanceTest
{
    private static readonly string AcceptedFile = Path.Combine(AppContext.BaseDirectory, "Conformance", "xsd-accepted-failures.md");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60 * 60 * 1000, CooperativeCancellation = true)]
    public async Task TheSuitePassesForXsd10() => await RunAsync(XsdVersion.V10);

    [TestMethod]
    [Timeout(60 * 60 * 1000, CooperativeCancellation = true)]
    public async Task TheSuitePassesForXsd11() => await RunAsync(XsdVersion.V11);

    private async Task RunAsync(XsdVersion version)
    {
        var dir = await XsdTestSuite.GetDirectoryAsync();
        var result = new XsdRunner(dir, Environment.GetEnvironmentVariable("XSDTESTS_ONLY")).Run(version, this.TestContext.CancellationToken);
        var lines = result.Sets.SelectMany(s => s.FailLines.Concat(s.UnsupportedLines)).ToList();
        await File.WriteAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "xsd-fails-" + version.ID + ".txt"), lines, this.TestContext.CancellationToken);
        this.TestContext.WriteLine(result.Summary);
        foreach (var line in lines)
            this.TestContext.WriteLine(line);

        Assert.IsEmpty(result.LoadErrors, "test sets that could not be read: " + string.Join("; ", result.LoadErrors));
        Assert.AreEqual(0, result.Unsupported, "cases without a verdict: " + string.Join("; ", result.Sets.SelectMany(s => s.UnsupportedLines).Take(20)));
        var missing = XsdAcceptedFailures.GetUndocumented(XsdAcceptedFailures.GetDocumentedNames(await File.ReadAllTextAsync(AcceptedFile, this.TestContext.CancellationToken), version), result.FailNames);
        Assert.IsEmpty(missing, "undocumented failures: fix them, or add them with a reason to xsd-accepted-failures.md: " +
            string.Join("; ", result.Sets.SelectMany(s => s.FailLines).Where(l => missing.Any(m => l.Contains(" " + m + " <<", StringComparison.Ordinal))).Take(50)));
        if (Environment.GetEnvironmentVariable("XSDTESTS_ONLY") is not { Length: > 0 })
            Assert.IsGreaterThan(35000, result.Applicable, result.Summary);
    }
}
