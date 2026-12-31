// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>A <c>testSet</c> file: its groups and the folder its references are relative to.</summary>
internal sealed record XsdTestSet(string Name, string Version, string Dir, List<XsdTestGroup> Groups);
