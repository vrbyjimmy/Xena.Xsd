// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Test class for the XML declaration of instances validated from text: an encoding name that is no
/// <code>EncName</code> (XML 1.0 production 81) makes the instance not well-formed, a version number
/// 1.x other than 1.0 and 1.1 is read as 1.0 (section 2.8). Ported from go-xslt
/// (TestWellFormedSources).
/// </summary>
[TestClass]
public sealed class XsdXmlDeclarationTest
{
    [TestMethod]
    public void TestValidateText()
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText("<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'>" +
            "<xs:element name='a' type='xs:string'/></xs:schema>", null)], XsdVersion.V11, new XsdCompileOptions());
        foreach (var decl in new string[] { "", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>", "<?xml\n version = '1.0'\tencoding = 'utf-8' standalone = 'no' ?>\n", "<?xml version=\"1.2\"?>", "<?xml version='1.10' standalone='yes'?>" })
            Assert.IsTrue(schema.ValidateText(decl + "<a>x</a>").Valid, decl);
        foreach (var decl in new string[] { "<?xml version=\"1.0\" encoding=\"\"?>", "<?xml version=\"1.0\" encoding=\" UTF-8\"?>", "<?xml version=\"1.0\" encoding=\"8bit\"?>", "<?xml version=\"2.0\"?>" })
            Assert.IsFalse(schema.ValidateText(decl + "<a>x</a>").Valid, decl);
    }
}
