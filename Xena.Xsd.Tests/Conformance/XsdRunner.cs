// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Collections.Concurrent;

namespace Xena.Xsd.Tests.Conformance;

/// <summary>
/// Runs the W3C XML Schema test suite against the validator of Xena.Xsd (phoxtrot XsdRunner with its NativeXsdTestValidator): every test
/// set on its own, on worker threads with a large stack, scored as the suite and its version tokens say.
/// </summary>
internal sealed class XsdRunner(string suiteDir, string? only = null)
{
    /// <summary>The stack of a worker thread: deep schemas and instances of the suite need more than the default.</summary>
    private const int WorkerStackBytes = 256 * 1024 * 1024;

    private static string CrashMessage(Exception ex) => "validator crashed: " + ex.GetType().FullName + (ex.Message.Length == 0 ? "" : ": " + ex.Message);

    private static string OneLine(string? text) => text == null ? "" : text.Trim().Replace('\n', ' ').Replace('\r', ' ');

    private static void Fail(XsdSetResult result, string name, string expected, string href, string? message) =>
        result.AddFail(name, "FAIL exp=" + expected + " " + name + " <<" + href + ">>" + (message == null ? "" : " || " + OneLine(message)));

    private static void Unsupported(XsdSetResult result, string name, string expected, string? message) =>
        result.AddUnsupported("UNSUP exp=" + expected + " " + name + (message == null ? "" : " || " + OneLine(message)));

    private static void Score(XsdSetResult result, string name, string expected, string href, XsdVerdict verdict)
    {
        if (verdict.IsUnsupported)
            Unsupported(result, name, expected, verdict.Message);
        else if (XsdSuiteRules.IsVerdictOk(verdict.IsValid, expected))
            result.AddPass();
        else
            Fail(result, name, expected, href, verdict.IsValid ? "validator says valid" : verdict.Message);
    }

    private static XsdCompileResult Compile(List<string> documents, XsdVersion version)
    {
        try
        {
            var options = new XsdCompileOptions().SetFileAccess(XsdFileAccess.LocalFiles);
            return new XsdCompileResult(XsdSchema.CompileFiles(documents, version, options), XsdVerdict.Valid());
        }
        catch (XsdInvalidException ex)
        {
            return new XsdCompileResult(null, XsdVerdict.Invalid(ex.Message));
        }
        catch (XsdUnsupportedException ex)
        {
            return new XsdCompileResult(null, XsdVerdict.Unsupported(ex.Message));
        }
        catch (IOException ex)
        {
            return new XsdCompileResult(null, XsdVerdict.Invalid("cannot read a schema document: " + ex.Message));
        }
    }

    private static XsdVerdict Validate(XsdSchema schema, string instance)
    {
        try
        {
            // The suite tests schema location hints, which are off by default
            var result = schema.Validate(instance, new XsdValidationOptions().SetFollowSchemaLocationHints(true));
            if (result.Valid)
                return XsdVerdict.Valid();
            return XsdVerdict.Invalid(result.Errors.Count == 0 ? null : result.Errors[0].ToString());
        }
        catch (XsdInvalidException ex)
        {
            return XsdVerdict.Invalid(ex.Message);
        }
        catch (XsdUnsupportedException ex)
        {
            return XsdVerdict.Unsupported(ex.Message);
        }
    }

    private static string? GetInstanceExpected(XsdInstanceTest test, string dir, ISet<string> claimed, XsdSetResult result)
    {
        // Test-level version gate (a 1.1-only instance twin)
        if (!XsdSuiteRules.IsVersionApplicable(test.Version, claimed))
            return null;
        var expected = XsdSuiteRules.GetExpectedValidity(test.Expected, claimed);
        if (expected == null || expected == XsdSuiteRules.Indeterminate)
        {
            result.AddSkip("no-instance-verdict");
            return null;
        }
        if (XsdSuiteRules.IsQueried(test.CurrentStatuses))
        {
            // W3C-disputed verdict: excluded from the denominator
            result.AddQueried();
            return null;
        }
        if (!File.Exists(Path.GetFullPath(Path.Combine(dir, test.Document))))
        {
            result.AddSkip("missing-instance-file");
            return null;
        }
        return expected;
    }

    private static void ValidateInstance(XsdSchema schema, XsdInstanceTest test, string expected, string dir, XsdSetResult result)
    {
        XsdVerdict verdict;
        try
        {
            verdict = Validate(schema, Path.GetFullPath(Path.Combine(dir, test.Document)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Fail(result, test.Name, expected, test.Document, CrashMessage(ex));
            return;
        }
        Score(result, test.Name, expected, test.Document, verdict);
    }

    private static void RunSchemalessInstances(XsdTestGroup group, string dir, XsdVersion version, ISet<string> claimed, XsdSetResult result)
    {
        foreach (var test in group.InstanceTests)
        {
            var expected = GetInstanceExpected(test, dir, claimed, result);
            if (expected == null)
                continue;
            XsdCompileResult compiled;
            try
            {
                compiled = Compile([], version);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Fail(result, test.Name, expected, test.Document, CrashMessage(ex));
                continue;
            }
            if (compiled.Schema == null)
            {
                if (compiled.Verdict.IsUnsupported)
                    Unsupported(result, test.Name, expected, compiled.Verdict.Message);
                else
                    Fail(result, test.Name, expected, test.Document, compiled.Verdict.Message);
                continue;
            }
            ValidateInstance(compiled.Schema, test, expected, dir, result);
        }
    }

    private static void RunGroup(XsdTestGroup group, string dir, XsdVersion version, ISet<string> claimed, XsdSetResult result)
    {
        // Not applicable to this version: excluded from the denominator
        if (!XsdSuiteRules.IsVersionApplicable(group.Version, claimed))
            return;
        var schemaTest = group.SchemaTest;
        if (schemaTest == null)
        {
            RunSchemalessInstances(group, dir, version, claimed, result);
            return;
        }

        // Schema test out of scope: the instance verdicts have nothing to stand on
        if (!XsdSuiteRules.IsVersionApplicable(schemaTest.Version, claimed))
            return;
        var schemaExpected = XsdSuiteRules.GetExpectedValidity(schemaTest.Expected, claimed);
        if (schemaExpected == null || schemaExpected == XsdSuiteRules.Indeterminate)
        {
            result.AddSkip("no-schema-verdict");
            return;
        }
        List<string> docs = [];
        foreach (var href in schemaTest.Documents)
        {
            var doc = Path.GetFullPath(Path.Combine(dir, href));
            if (!File.Exists(doc))
            {
                result.AddSkip("missing-schema-file");
                return;
            }
            docs.Add(doc);
        }
        if (docs.Count == 0)
        {
            result.AddSkip("no-schema-doc");
            return;
        }
        var schemaHref = schemaTest.Documents[0];
        XsdCompileResult compiled;
        try
        {
            compiled = Compile(docs, version);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A W3C-disputed verdict stays out of the denominator, crash or not
            if (XsdSuiteRules.IsQueried(schemaTest.CurrentStatuses))
                return;
            Fail(result, schemaTest.Name, schemaExpected, schemaHref, CrashMessage(ex));
            return;
        }
        if (XsdSuiteRules.IsQueried(schemaTest.CurrentStatuses))
            result.AddQueried();
        else
            Score(result, schemaTest.Name, schemaExpected, schemaHref, compiled.Verdict);

        // Instance tests only make sense when the schema is expected to be valid
        if (schemaExpected != XsdSuiteRules.Valid)
            return;
        foreach (var test in group.InstanceTests)
        {
            var expected = GetInstanceExpected(test, dir, claimed, result);
            if (expected == null)
                continue;
            if (compiled.Schema != null)
                ValidateInstance(compiled.Schema, test, expected, dir, result);
            else if (compiled.Verdict.IsUnsupported)
                Unsupported(result, test.Name, expected, compiled.Verdict.Message);
            else
                Fail(result, test.Name, expected, test.Document, "schema rejected: " + compiled.Verdict.Message);
        }
    }

    private XsdSetResult RunSet(string href, XsdVersion version, ISet<string> claimed)
    {
        var ret = new XsdSetResult(href);
        XsdTestSet set;
        try
        {
            set = XsdCatalogReader.ReadTestSet(Path.Combine(suiteDir, href));
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
        {
            ret.LoadError = ex.Message;
            return ret;
        }

        // The whole set is out of scope for this version (the 1.1-only sets)
        if (!XsdSuiteRules.IsVersionApplicable(set.Version, claimed))
            return ret;
        foreach (var group in set.Groups)
            RunGroup(group, set.Dir, version, claimed, ret);
        return ret;
    }

    /// <summary>Runs the suite for a version.</summary>
    /// <param name="version">The version.</param>
    /// <param name="cancellationToken">Stops the run (its workers are background threads, left to end with the process).</param>
    /// <returns>The results, in the order of the sets in the suite.</returns>
    public XsdRunResult Run(XsdVersion version, CancellationToken cancellationToken)
    {
        var refs = XsdCatalogReader.ReadSuite(Path.Combine(suiteDir, "suite.xml")).Where(h => only == null || h.Contains(only, StringComparison.Ordinal)).ToList();
        var claimed = XsdSuiteRules.GetClaimedTokens(version);
        var results = new XsdSetResult[refs.Count];
        var next = -1;
        var threads = new List<Thread>();
        var errors = new ConcurrentQueue<Exception>();
        for (var t = 0; t < Math.Max(1, Environment.ProcessorCount); t++)
        {
            var thread = new Thread(
                () =>
                {
                    int i;
                    while (!cancellationToken.IsCancellationRequested && (i = Interlocked.Increment(ref next)) < refs.Count)
                    {
                        try
                        {
                            results[i] = this.RunSet(refs[i], version, claimed);
                        }
                        catch (Exception ex) when (ex is not OutOfMemoryException)
                        {
                            // RunSet guards every call of the validator, so this is a harness bug
                            results[i] = new XsdSetResult(refs[i]) { LoadError = "harness error: " + ex };
                            errors.Enqueue(ex);
                        }
                    }
                },
                WorkerStackBytes)
            { IsBackground = true, Name = "xsdtests-" + t };
            threads.Add(thread);
            thread.Start();
        }
        foreach (var thread in threads)
        {
            // A hang in the validator must not outlast the timeout of the test
            while (!thread.Join(500))
                cancellationToken.ThrowIfCancellationRequested();
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new XsdRunResult(version, [.. results]);
    }
}
