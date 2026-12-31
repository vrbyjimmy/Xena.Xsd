// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Rule cases of go-xslt (Tim Riep, Apache License 2.0) v0.5.3, from the tables
/// of &lt;code&gt;internal/xsd/*_rules_test.go&lt;/code&gt; (commits a3d873a, 159b995,
/// 82a2630, 03ce827, 91280ab, 426d489, 23a4616, bffbee2, 6822efd, 8b6c177,
/// da1cdac and the error codes of the review): override contents, the
/// governing declaration in large models and with open content,
/// &lt;code&gt;$value&lt;/code&gt; of lists and unions, type tables and extended simple
/// content in a restriction, fixed values and fixed bounds as values, attribute
/// wildcard unions and redefinitions, xs:all members shared in a restriction,
/// redefine circles, keys on wildcard attributes and the assessment under
/// wildcards. Each case is a directory of the test resources
/// &lt;code&gt;go-xslt-rules&lt;/code&gt; with the schema &lt;code&gt;__main.xsd&lt;/code&gt;, the
/// documents it refers to and the instances; &lt;code&gt;cases.txt&lt;/code&gt; gives the
/// version, the expected schema outcome and the expected instance verdicts.
/// </summary>
[TestClass]
public sealed class XsdGoXsltRuleCasesTest
{
    [TestMethod]
    public void TestRuleCases()
    {
        string root = XsdTestSupport.ResourceDir("go-xslt-rules");
        List<string> wrong = new();
        int checks = 0;
        foreach (var line in File.ReadAllLines(root.Resolve("cases.txt"), System.Text.Encoding.UTF8))
        {
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                continue;
            string[] cols = line.JavaSplit("\t");
            string label = cols[0];
            XsdVersion version = "1.0".Equals(cols[1]) ? XsdVersion.V10 : XsdVersion.V11;
            string want = cols[2];
            string dir = root.Resolve(label);
            string? error = null;
            XsdSchema? schema = null;
            try
            {
                schema = XsdSchema.CompileFiles([dir.Resolve("__main.xsd")], version, null);
            }
            catch (Exception ex) when (ex is XsdInvalidException || ex is XsdUnsupportedException)
            {
                error = ex.Message;
            }
            checks++;
            if ("-".Equals(want))
            {
                if (error != null)
                {
                    wrong.Add(label + ": schema does not compile: " + error);
                    continue;
                }
            }
            else
            {
                if (error == null)
                    wrong.Add(label + ": schema compiles, want an error " + want);
                else
                    if (!"!".Equals(want) && !error.Contains(want))
                        wrong.Add(label + ": got " + error + ", want " + want);
                continue;
            }
            for (int i = 3; i < cols.Length; i++)
            {
                string file = cols[i] [0..(cols[i].Length - 2)];
                bool wantValid = cols[i].EndsWith("+", StringComparison.Ordinal);
                string instance = File.ReadAllText(dir.Resolve(file), System.Text.Encoding.UTF8);
                // Location hints are followed where an instance gives one
                XsdTestSupport.Verdict got = XsdTestSupport.Validate(schema!, instance, instance.Contains("ocation="));
                checks++;
                if (got == XsdTestSupport.Verdict.Unsupported || (got == XsdTestSupport.Verdict.Valid) != wantValid)
                    wrong.Add(label + " " + file + ": " + got + ", want " + (wantValid ? "valid" : "invalid"));
            }
        }
        Assert.IsTrue(wrong.Count == 0 && checks > 0, checks + " checks: " + wrong);
    }
}
