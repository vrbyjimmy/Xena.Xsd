// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd.Tests;

/// <summary>
/// Shared helpers of the spec tests ported from go-xslt's
/// <code>internal/xsd/*_test.go</code>. go-xslt fails a test on
/// <code>ErrUnsupported</code>; while the port is incomplete (phases V3 to V5)
/// an unsupported outcome is tolerated and counted as undecided, but a decided
/// verdict must be the expected one.
/// </summary>
internal static class XsdTestSupport
{
    /// <summary>Run a case under XSD 1.0 and 1.1.</summary>
    internal const int VerBoth = 0;
    /// <summary>Run a case under XSD 1.0 only.</summary>
    internal const int Ver10 = 1;
    /// <summary>Run a case under XSD 1.1 only.</summary>
    internal const int Ver11 = 2;
    /// <summary>Added to a selector: a case go-xslt itself gets wrong (skipped).</summary>
    internal const int SkipBug = 10;



    /// <summary>A schema verdict.</summary>
    internal enum Verdict
    {
        Valid,
            Invalid,
            Unsupported
    }

    /// <summary>An instance check of a case.</summary>
    internal sealed record DocCheck(string Instance, bool Valid)
    {}

    /// <summary>A schema case.</summary>
    internal sealed record Case(string Name, int Ver, string Schema, bool Valid, params DocCheck[] Docs)
    {}

    /// <summary>The result of a compile.</summary>
    internal sealed record Compiled(Verdict Verdict, XsdSchema? Schema, string? Message)
    {}

    /// <summary>The rule of a RuleCase that accepts any error.</summary>
    internal const string AnyRule = "*";

    /// <summary>An instance case of a spec clause test.</summary>
    internal sealed record RuleCase(string Name, int Ver, string Schema, string Instance, string Rule)
    {}

    /// <summary>Counts of decided and undecided outcomes and the wrong verdicts.</summary>
    internal sealed class Tally
    {
        internal int decided;
        internal int undecided;
        internal readonly List<string> wrong = new();

        /// <summary>
        /// Log the counts and check that every verdict was decided: no construct
        /// is unsupported any more.
        /// </summary>
        internal void Finish(string what)
        {
            Console.WriteLine(what + ": " + this.decided + " decided");
            Assert.AreEqual(0, this.undecided, what + ": undecided verdicts");
        }
    }


    internal static List<XsdVersion> VersionsOf(int sel)
    {
        switch (sel % SkipBug)
        {
            case Ver10:
                return [XsdVersion.V10];
            case Ver11:
                return [XsdVersion.V11];
            default:
                return [XsdVersion.V10, XsdVersion.V11];
        }
    }

    /// <summary>go-xslt <code>reprSchema</code>: wrap a body in xs:schema unless it already is one.</summary>
    internal static string ReprSchema(string body)
    {
        if (body.Strip().StartsWith("<xs:schema", StringComparison.Ordinal))
            return body;
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" + body + "</xs:schema>";
    }


    internal static string ResourceDir(string name)
    {
        return System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", name);
    }

    internal static Compiled Compile(string schemaText, string? baseDir, XsdVersion version)
    {
        try
        {
            XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(schemaText, baseDir)], version, null);
            return new Compiled(Verdict.Valid, schema, null);
        }
        catch (XsdInvalidException ex)
        {
            return new Compiled(Verdict.Invalid, null, ex.Message);
        }
        catch (XsdUnsupportedException ex)
        {
            return new Compiled(Verdict.Unsupported, null, ex.Message);
        }
    }

    internal static Verdict Validate(XsdSchema schema, string instance, bool followHints)
    {
        try
        {
            XsdValidationOptions options = new XsdValidationOptions().SetFollowSchemaLocationHints(followHints);
            return schema.ValidateText(instance, options).Valid ? Verdict.Valid : Verdict.Invalid;
        }
        catch (XsdInvalidException)
        {
            return Verdict.Invalid;
        }
        catch (XsdUnsupportedException)
        {
            return Verdict.Unsupported;
        }
    }

    internal static Verdict Validate(XsdSchema schema, string instance)
    {
        return Validate(schema, instance, XsdValidationOptions.DefaultFollowSchemaLocationHints);
    }

    /// <summary>
    /// Run rule cases: compile each schema under each selected version and
    /// validate the instance; every outcome must be the expected one.
    /// </summary>
    internal static void AssertRuleCases(string what, params RuleCase[] cases)
    {
        AssertRuleCases(what, false, cases);
    }

    /// <summary>
    /// Run rule cases: compile each schema under each selected version and
    /// validate the instance; every outcome must be the expected one.
    /// </summary>
    internal static void AssertRuleCases(string what, bool allCodes, params RuleCase[] cases)
    {
        List<string> wrong = new();
        int run = 0;
        foreach (RuleCase @case in cases)
            foreach (var version in VersionsOf(@case.Ver))
            {
                string label = @case.Name + "/" + version.ID;
                Compiled compiled = Compile(@case.Schema, null, version);
                if (compiled.Verdict != Verdict.Valid)
                {
                    wrong.Add(label + ": schema does not compile: " + compiled.Message);
                    continue;
                }
                run++;
                string got;
                try
                {
                    XsdValidationResult result = compiled.Schema!.ValidateText(@case.Instance);
                    if (result.Valid)
                        got = "";
                    else
                        if (allCodes)
                        {
                            StringBuilder sb = new StringBuilder();
                            foreach (var error in result.Errors)
                            {
                                if (sb.Length > 0)
                                    sb.Append(' ');
                                sb.Append(error.Code);
                            }
                            got = sb.ToString();
                        }
                        else
                            got = result.Errors.FirstOrNull()!.Code;
                }
                catch (XsdInvalidException ex)
                {
                    got = ex.Error.Code;
                }
                catch (XsdUnsupportedException ex)
                {
                    wrong.Add(label + ": unsupported: " + ex.Message);
                    continue;
                }
                bool ok = AnyRule.Equals(@case.Rule) ? got.Length != 0 : @case.Rule.Equals(got);
                if (!ok)
                    wrong.Add(label + ": got '" + got + "', want '" + @case.Rule + "'");
            }
        Console.WriteLine(what + ": " + run + " instance checks");
        Assert.IsTrue(wrong.Count == 0, what + ": " + wrong);
    }

    /// <summary>
    /// An instance and the rule it violates: "" when it is valid, otherwise a
    /// text the code of its first error contains (go-xslt <code>wsCase</code>).
    /// </summary>
    internal sealed record CodeCase(string Instance, string Rule)
    {}

    /// <summary>
    /// Compile a schema under each selected version and check every instance
    /// (go-xslt <code>wsCheck</code>, <code>check11</code>): valid when the rule
    /// is empty, otherwise invalid with a first error whose code contains the
    /// rule. With <code>bBothPaths</code> the validity is also checked through
    /// the schema-aware validation of a parsed tree.
    /// </summary>
    internal static void AssertCodeCases(string what, string schema, int ver, bool bothPaths, IEnumerable<CodeCase> cases)
    {
        List<string> wrong = new();
        foreach (var version in VersionsOf(ver))
        {
            Compiled compiled = Compile(schema, null, version);
            Assert.IsTrue(compiled.Verdict == Verdict.Valid, what + "/" + version.ID + ": " + compiled.Message);
            IXdmSchemaSet? set = bothPaths ? XsdSchemaProvider.CreateSchemaSet(compiled.Schema!) : null;
            foreach (CodeCase @case in cases)
            {
                string label = @case.Instance + "/" + version.ID;
                bool wantValid = @case.Rule.Length == 0;
                XsdValidationResult result = compiled.Schema!.ValidateText(@case.Instance);
                if (result.Valid != wantValid)
                    wrong.Add(label + ": valid=" + result.Valid + " " + JavaExtensions.JavaString(result.Errors) + ", want '" + @case.Rule + "'");
                else
                    if (!wantValid && !result.Errors.FirstOrNull()!.Code.Contains(@case.Rule))
                        wrong.Add(label + ": rule '" + result.Errors.FirstOrNull()!.Code + "', want '" + @case.Rule + "'");
                if (set != null)
                {
                    bool valid = true;
                    try
                    {
                        set.ValidateDocument(TestXml.Parse(false, @case.Instance));
                    }
                    catch (XdmValidationException)
                    {
                        valid = false;
                    }
                    catch (System.Xml.XmlException ex)
                    {
                        wrong.Add(label + ": not parsed: " + ex.Message);
                        continue;
                    }
                    if (valid != wantValid)
                        wrong.Add(label + ": validateDocument valid=" + valid);
                }
            }
        }
        Assert.IsTrue(wrong.Count == 0, what + ": " + wrong);
    }

    /// <summary>
    /// Compile a schema under each selected version and check the validity of
    /// every instance twice: with XsdSchema.validateText(String) and with
    /// the schema-aware validation of a parsed tree
    /// (IXdmSchemaSet.validateDocument, the in-place annotation path).
    /// </summary>
    internal static void AssertValidityBothPaths(string what, string schema, int ver, params DocCheck[] docs)
    {
        List<string> wrong = new();
        foreach (var version in VersionsOf(ver))
        {
            Compiled compiled = Compile(schema, null, version);
            Assert.IsTrue(compiled.Verdict == Verdict.Valid, what + "/" + version.ID + ": " + compiled.Message);
            IXdmSchemaSet set = XsdSchemaProvider.CreateSchemaSet(compiled.Schema!);
            foreach (var doc in docs)
            {
                string label = doc.Instance + "/" + version.ID;
                XsdValidationResult result = compiled.Schema!.ValidateText(doc.Instance);
                if (result.Valid != doc.Valid)
                    wrong.Add(label + ": validateText valid=" + result.Valid + " " + JavaExtensions.JavaString(result.Errors));
                bool valid = true;
                try
                {
                    set.ValidateDocument(TestXml.Parse(false, doc.Instance));
                }
                catch (XdmValidationException)
                {
                    valid = false;
                }
                catch (System.Xml.XmlException ex)
                {
                    wrong.Add(label + ": not parsed: " + ex.Message);
                    continue;
                }
                if (valid != doc.Valid)
                    wrong.Add(label + ": validateDocument valid=" + valid);
            }
        }
        Assert.IsTrue(wrong.Count == 0, what + ": " + wrong);
    }

    /// <summary>
    /// Run cases: compile each schema under each selected version, compare the
    /// decided verdicts, and run the instance checks of valid schemas, with the
    /// default for schema location hints.
    /// </summary>
    internal static Tally RunCases(Case[] cases, string? baseDir, bool wrapBody)
    {
        return RunCases(cases, baseDir, wrapBody, XsdValidationOptions.DefaultFollowSchemaLocationHints);
    }

    /// <summary>
    /// Run cases: compile each schema under each selected version, compare the
    /// decided verdicts, and run the instance checks of valid schemas, following
    /// the schema location hints of the instances if asked.
    /// </summary>
    internal static Tally RunCases(Case[] cases, string? baseDir, bool wrapBody, bool followHints)
    {
        Tally ret = new Tally();
        foreach (Case @case in cases)
        {
            if (@case.Ver >= SkipBug)
                continue;
            foreach (var version in VersionsOf(@case.Ver))
            {
                string label = @case.Name + "/" + version.ID;
                Compiled compiled = Compile(wrapBody ? ReprSchema(@case.Schema) : @case.Schema, baseDir, version);
                if (compiled.Verdict == Verdict.Unsupported)
                {
                    ret.undecided++;
                    continue;
                }
                ret.decided++;
                bool valid = compiled.Verdict == Verdict.Valid;
                if (valid != @case.Valid)
                {
                    ret.wrong.Add(label + ": schema valid=" + valid + ", want " + @case.Valid + " (" + compiled.Message + ")");
                    continue;
                }
                if (compiled.Schema != null)
                    foreach (var doc in @case.Docs)
                    {
                        Verdict docType = Validate(compiled.Schema, doc.Instance, followHints);
                        if (docType == Verdict.Unsupported)
                        {
                            ret.undecided++;
                            continue;
                        }
                        ret.decided++;
                        if ((docType == Verdict.Valid) != doc.Valid)
                            ret.wrong.Add(label + ": " + doc.Instance + " valid=" + (docType == Verdict.Valid) + ", want " + doc.Valid);
                    }
            }
        }
        return ret;
    }
}
