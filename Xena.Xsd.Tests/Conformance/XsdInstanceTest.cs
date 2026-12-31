// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>An <c>instanceTest</c>: its instance document (relative to the test set), expected validities and current statuses.</summary>
internal sealed record XsdInstanceTest(string Name, string Version, string Document, List<XsdExpected> Expected, List<string> CurrentStatuses);
