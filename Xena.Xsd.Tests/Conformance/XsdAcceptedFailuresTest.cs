// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of the tests of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>The accepted failures of each version are those of its section of <c>xsd-accepted-failures.md</c>.</summary>
[TestClass]
public sealed class XsdAcceptedFailuresTest
{
    private const string Markdown = """
        # Title `notACase`

        Intro naming `alsoNotACase`.

        ## XSD 1.0

        ### `a10`, `b10`
        Reason, naming `notInAList` in a sentence.

        * `c10`, `d10`

        ## XSD 1.1

        ### `a11`
        """;

    [TestMethod]
    public void EachVersionAcceptsTheNamesOfItsSection()
    {
        CollectionAssert.AreEquivalent(new[] { "a10", "b10", "c10", "d10" }, XsdAcceptedFailures.GetDocumentedNames(Markdown, XsdVersion.V10).ToList());
        CollectionAssert.AreEquivalent(new[] { "a11" }, XsdAcceptedFailures.GetDocumentedNames(Markdown, XsdVersion.V11).ToList());
    }

    [TestMethod]
    public void TheFileOfTheTestsNamesBothVersions()
    {
        var markdown = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Conformance", "xsd-accepted-failures.md"));

        Assert.HasCount(5, XsdAcceptedFailures.GetDocumentedNames(markdown, XsdVersion.V10));
        Assert.HasCount(4, XsdAcceptedFailures.GetDocumentedNames(markdown, XsdVersion.V11));
    }
}
