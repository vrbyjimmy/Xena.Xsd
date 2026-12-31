// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>A <c>schemaTest</c>: its schema documents (relative to the test set), expected validities and current statuses.</summary>
internal sealed record XsdSchemaTest(string Name, string Version, List<string> Documents, List<XsdExpected> Expected, List<string> CurrentStatuses);
