// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>A <c>testGroup</c>: at most one schema test and its instance tests.</summary>
internal sealed record XsdTestGroup(string Name, string Version, XsdSchemaTest? SchemaTest, List<XsdInstanceTest> InstanceTests);
