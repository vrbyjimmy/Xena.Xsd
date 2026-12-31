// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// The validation cache of simple types (XsdSimpleType.ValidationCache, go-xslt
/// <code>cacheSimpleTypes</code> and <code>allValid</code>): a type whose chain accepts every string
/// skips the validation, the cached primitive and whiteSpace replace the walk up the chain, the
/// bounding facets are cast once, and a union member whose primitive refuses a lexical is skipped
/// without validating it. The differential properties compare every verdict with the one of the same
/// type in a second compilation of the schema whose caches are removed, which takes the general path.
/// </summary>
[TestClass]
public sealed class XsdValidationCachePropertyTest
{
    /// <summary>Built-in bases of the generated chains: the string family and others.</summary>
    private static readonly string[] Bases = { "string",
        "normalizedString",
        "token",
        "anySimpleType",
        "language",
        "NMTOKEN",
        "Name",
        "ID",
        "anyURI",
        "QName",
        "decimal",
        "int",
        "date",
        "boolean" };
    /// <summary>The facets of one restriction step; a combination the base does not allow gives no schema.</summary>
    private static readonly string[] Facets = { "",
        "",
        "<xs:whiteSpace value=\"collapse\"/>",
        "<xs:whiteSpace value=\"replace\"/>",
        "<xs:maxLength value=\"3\"/>",
        "<xs:pattern value=\"[a-z0-9 ]*\"/>",
        "<xs:enumeration value=\"a\"/><xs:enumeration value=\"1\"/>",
        "<xs:assertion test=\"string-length(string($value)) lt 4\"/>",
        "<xs:explicitTimezone value=\"required\"/>",
        "<xs:minInclusive value=\" 1 \"/>",
        "<xs:maxExclusive value=\"5\"/>",
        "<xs:minExclusive value=\"2000-01-01\"/>" };
    /// <summary>The characters of the generated values: XML white space, other white space, markup.</summary>
    private const string ValueChars = "a1 \t\n\r-:.Z\u00A0\u00E9&";

    /// <summary>The member types of the generated unions: built-ins and restrictions with facets.</summary>
    private static readonly string[] Members = { "xs:int",
        "xs:decimal",
        "xs:double",
        "xs:boolean",
        "xs:date",
        "xs:NCName",
        "xs:token",
        "xs:hexBinary",
        "small",
        "early",
        "letters",
        "nums" };
    /// <summary>The characters of the generated union values.</summary>
    private const string UnionValueChars = "a1 5-.0eEINF+Z:";


    private static string UnionSchema(List<int> members)
    {
        StringBuilder sb = new StringBuilder(XsdPropertyTestHelper.SchemaStart);
        sb.Append("<xs:simpleType name=\"small\"><xs:restriction base=\"xs:integer\"><xs:minInclusive value=\" -3 \"/>")
              .Append("<xs:maxExclusive value=\"50\"/></xs:restriction></xs:simpleType>")
              .Append("<xs:simpleType name=\"early\"><xs:restriction base=\"xs:date\"><xs:maxInclusive value=\"2000-01-01Z\"/>")
              .Append("</xs:restriction></xs:simpleType>")
              .Append("<xs:simpleType name=\"letters\"><xs:restriction base=\"xs:string\"><xs:pattern value=\"[a-z]+\"/>")
              .Append("</xs:restriction></xs:simpleType>")
              .Append("<xs:simpleType name=\"nums\"><xs:list itemType=\"xs:int\"/></xs:simpleType>")
              .Append("<xs:simpleType name=\"u\"><xs:union memberTypes=\"");
        for (int i = 0; i < members.Count; i++)
            sb.Append(i == 0 ? "" : " ").Append(Members[members[i]]);
        return sb.Append("\"/></xs:simpleType>").Append(XsdPropertyTestHelper.SchemaEnd).ToString();
    }


    private static string ChainSchema(string @base, List<int> facets)
    {
        StringBuilder sb = new StringBuilder(XsdPropertyTestHelper.SchemaStart);
        for (int i = 0; i < facets.Count; i++)
        {
            sb.Append("<xs:simpleType name=\"t")
                  .Append(i)
                  .Append("\"><xs:restriction base=\"")
                  .Append(i == 0 ? "xs:" + @base : "t" + (i - 1))
                  .Append("\">")
                  .Append(Facets[facets[i]])
                  .Append("</xs:restriction></xs:simpleType>");
        }
        return sb.Append(XsdPropertyTestHelper.SchemaEnd).ToString();
    }


    private static string VerdictImpl(XsdSimpleType type, string raw, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.ValidateIn(type, raw, null, version);
            return "";
        }
        catch (XsdInvalidException ex)
        {
            return ex.Error.Code;
        }
    }

    /// <summary>Remove the cache of every simple type of the schema, so that validation takes the general path.</summary>
    private static void ClearCaches(XsdSchema schema)
    {
        foreach (var type in schema.types.Values)
            if (type is XsdSimpleType st)
                st.validationCache = null;
    }

    /// <summary>
    /// Differential property: a chain of one to three restrictions of a built-in type, each step with
    /// no facet, a whiteSpace facet or a constraining facet (or an assertion under 1.1), gives every
    /// value the same verdict with the cache (the fast path for a chain that accepts every string, the
    /// cached primitive and whiteSpace otherwise) as without it.
    /// </summary>
    [TestMethod]
    public void TestCacheMatchesGeneralPath()
    {
        Dictionary<string, XsdSchema?> schemas = new();
        Dictionary<string, XsdSchema?> general = new();
        AtomicInteger accepting = new AtomicInteger();
        AtomicInteger others = new AtomicInteger();
        new PropertyChecker().SetTries(3000)
                                                    .ForAll(Generators.Of(Bases), Generators.Lists(Generators.Ints(0, Facets.Length - 1), 1, 3), Generators.Booleans(), Generators.Strings(ValueChars, 0, 6), (@base, facets, v11, raw) => {
                                                                          XsdVersion version = v11 ? XsdVersion.V11
                                                                              : XsdVersion.V10;
                                                                          string schemaText = ChainSchema(@base, facets);
                                                                          string key = version.ID + schemaText;
                                                                          if (!schemas.ContainsKey(key))
                                                                          {
                                                                              Compiled compiled = XsdTestSupport.Compile(schemaText, null, version);
                                                                              bool valid = compiled.Verdict == Verdict.Valid;
                                                                              schemas[key] = valid ? compiled.Schema : null;
                                                                              if (valid)
                                                                              {
                                                                                  // The same schema once more, its caches removed
                                                                                  XsdSchema? plainSchema = XsdTestSupport.Compile(schemaText, null, version).Schema;
                                                                                  ClearCaches(plainSchema!);
                                                                                  general[key] = plainSchema;
                                                                              }
                                                                          }
                                                                          XsdSchema? schema = schemas.Get(key);
                                                                          if (schema == null)
                                                                              return;
                                                                          XsdName name = new XsdName("", "t" + (facets.Count - 1));
                                                                          XsdSimpleType? cached = (XsdSimpleType)schema.types.Get(name)!;
                                                                          XsdSimpleType? plain = (XsdSimpleType)general.Get(key!)!.types.Get(name)!;
                                                                          Assert.IsNotNull(cached!.validationCache, schemaText);
                                                                          string expected = VerdictImpl(plain!, raw, version);
                                                                          if (cached.validationCache.AcceptsEveryString)
                                                                          {
                                                                              accepting.IncrementAndGet();
                                                                              Assert.AreEqual("", expected, schemaText + " '" + raw + "'");
                                                                          }
                                                                          else
                                                                              others.IncrementAndGet();
                                                                          Assert.AreEqual(expected, VerdictImpl(cached, raw, version), schemaText + " '" + raw + "' " + version.ID);
                                                                      });
        Assert.IsTrue(accepting.Get() > 0, "no chain accepted every string");
        Assert.IsTrue(others.Get() > 0, "every chain accepted every string");
    }

    /// <summary>
    /// The types that accept every string are the facet-free restrictions of the string family over
    /// bases that are the same (whiteSpace facets allowed); a constraining facet, an assertion, a list,
    /// a union or another primitive at any step excludes a type. A value of an ID-like type (an atomic
    /// ID, IDREF or ENTITY, a list or a union) may carry an ID.
    /// </summary>
    [TestMethod]
    public void TestAcceptsEveryString()
    {
        string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:t" xmlns:t="urn:t">
            <xs:simpleType name="plain"><xs:restriction base="xs:string"/></xs:simpleType>
            <xs:simpleType name="plain2"><xs:restriction base="t:plain"/></xs:simpleType>
            <xs:simpleType name="tok"><xs:restriction base="xs:token"/></xs:simpleType>
            <xs:simpleType name="norm"><xs:restriction base="xs:normalizedString"><xs:whiteSpace value="collapse"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="bounded"><xs:restriction base="xs:string"><xs:maxLength value="3"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="bounded2"><xs:restriction base="t:bounded"/></xs:simpleType>
            <xs:simpleType name="pat"><xs:restriction base="xs:token"><xs:pattern value="[a-z]+"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="enum"><xs:restriction base="xs:string"><xs:enumeration value="a"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="nmtok"><xs:restriction base="xs:NMTOKEN"/></xs:simpleType>
            <xs:simpleType name="id"><xs:restriction base="xs:ID"/></xs:simpleType>
            <xs:simpleType name="uri"><xs:restriction base="xs:anyURI"/></xs:simpleType>
            <xs:simpleType name="num"><xs:restriction base="xs:decimal"/></xs:simpleType>
            <xs:simpleType name="lst"><xs:list itemType="xs:string"/></xs:simpleType>
            <xs:simpleType name="uni"><xs:union memberTypes="xs:string xs:int"/></xs:simpleType>
            <xs:element name="e" type="xs:string"/>
            </xs:schema>
            """;
        string asserted = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:a" xmlns:a="urn:a">
            <xs:simpleType name="ass"><xs:restriction base="xs:string"><xs:assertion test="string-length($value) lt 3"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="ass2"><xs:restriction base="a:ass"/></xs:simpleType>
            <xs:simpleType name="free"><xs:restriction base="xs:string"/></xs:simpleType>
            </xs:schema>
            """;
        Dictionary<string, bool> expected = new();
        foreach (var s in new string[] { "plain", "plain2", "tok", "norm", "free" })
            expected[s] = true;
        foreach (var s in new string[] { "bounded", "bounded2", "pat", "enum", "nmtok", "id", "uri", "num", "lst", "uni", "ass", "ass2" })
            expected[s] = false;
        Dictionary<string, bool> iDLike = new();
        iDLike["plain"] = false;
        iDLike["num"] = false;
        iDLike["id"] = true;
        iDLike["lst"] = true;
        iDLike["uni"] = true;
        int seen = 0;
        foreach (var version in new XsdVersion?[] { XsdVersion.V10, XsdVersion.V11, null })
        {
            // null: the assertions under 1.1
            Compiled compiled = version == null ? XsdTestSupport.Compile(asserted, null, XsdVersion.V11)
                                                                                                    : XsdTestSupport.Compile(schema, null, version.Value);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            foreach (var entry in compiled.Schema!.types)
            {
                if (!(entry.Value is XsdSimpleType st) ||
                    XsdConstants.NsXs.Equals(entry.Key.Space))
                    continue;
                string local = entry.Key.Local;
                string msg = version + " " + local;
                Assert.IsNotNull(st.validationCache, msg);
                Assert.AreEqual(expected.Get(local), (st.validationCache.AcceptsEveryString), msg);
                if (iDLike.ContainsKey(local))
                    Assert.AreEqual(iDLike.Get(local), (st.validationCache.IdLike), msg);
                seen++;
            }
            // The built-in reference of a declaration has a cache too
            XsdElementDecl? decl = compiled.Schema.elements.Get(new XsdName("urn:t", "e"));
            if (decl != null)
            {
                XsdSimpleType? st = (XsdSimpleType)decl.type!;
                Assert.IsNotNull(st!.validationCache);
                Assert.IsTrue(st.validationCache.AcceptsEveryString);
            }
        }
        Assert.AreEqual(14 + 14 + 3, seen);
    }

    /// <summary>
    /// Differential property: a union of two or three members (built-ins, bounded restrictions, a
    /// pattern restriction and a list) gives every value the same verdict and the same accepting member
    /// (XsdTypeDefinition.acceptingMember) with the caches (members refused by their primitive
    /// skipped without an exception, bounds cast once) as without them, where every member is validated
    /// and a refusal is an exception.
    /// </summary>
    [TestMethod]
    public void TestUnionMembersMatchGeneralPath()
    {
        Dictionary<string, XsdSchema[]> schemas = new();
        AtomicInteger refused = new AtomicInteger();
        XsdName name = new XsdName("", "u");
        new PropertyChecker().SetTries(3000)
                                                    .ForAll(Generators.Lists(Generators.Ints(0, Members.Length - 1), 2, 3), Generators.Booleans(), Generators.Strings(UnionValueChars, 0, 8), (members, v11, raw) => {
                                                                          XsdVersion version = v11 ? XsdVersion.V11
                                                                              : XsdVersion.V10;
                                                                          string schema = UnionSchema(members);
                                                                          XsdSchema[] pair = schemas.ComputeIfAbsent(version.ID + schema, k => {
                                                                              Compiled compiled = XsdTestSupport.Compile(schema, null, version);
                                                                              Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
                                                                              XsdSchema? plain = XsdTestSupport.Compile(schema, null, version).Schema;
                                                                              ClearCaches(plain!);
                                                                              return new XsdSchema[] { compiled.Schema!, plain! };
                                                                          });
                                                                          XsdSimpleType? cached = (XsdSimpleType)pair[0].types.Get(name)!;
                                                                          XsdSimpleType? plain = (XsdSimpleType)pair[1].types.Get(name)!;
                                                                          string msg = schema + " '" + raw + "' " + version.ID;
                                                                          Assert.AreEqual(VerdictImpl(plain!, raw, version), VerdictImpl(cached!, raw, version), msg);
                                                                          XsdSimpleType? memberCached = XsdTypeDefinition.AcceptingMember(cached!, raw, null, version);
                                                                          XsdSimpleType? memberPlain = XsdTypeDefinition.AcceptingMember(plain!, raw, null, version);
                                                                          Assert.AreEqual(memberPlain == null ? null : memberPlain.name, memberCached == null ? null : memberCached.name, msg);
                                                                          foreach (var member in cached.members)
                                                                              if (XsdSimpleTypeValidator.IsLexicallyRefused(member, raw, version))
                                                                              {
                                                                                  // A refusal without an exception is always a refusal
                                                                                  refused.IncrementAndGet();
                                                                                  Assert.IsTrue(VerdictImpl(member, raw, version).Length > 0, msg);
                                                                              }
                                                                      });
        Assert.IsTrue(refused.Get() > 0, "no member refused a value by its primitive");
    }
}
