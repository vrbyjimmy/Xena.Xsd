// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>An <c>expected</c> element of a test: the validity, for the versions its <c>version</c> attribute lists (empty for all).</summary>
internal sealed record XsdExpected(string Validity, string Version);
