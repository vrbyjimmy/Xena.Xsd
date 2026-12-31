// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Schema documents whose validity is decided by the XML representation of
/// schema components: the schema for schemas and the Schema Representation
/// Constraints (src-*) and component constraints of XSD 1.0 / 1.1 Part 1
/// section 3. Ported from go-xslt <code>schema_representation_test.go</code>.
/// </summary>
[TestClass]
public sealed class XsdSchemaRepresentationTest
{
    private const string Tns = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:t\" xmlns:t=\"urn:t\">";
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;

    private static readonly Case[] Cases = {
        new Case("xsd-namespace-attribute", VerBoth, "<xs:element name=\"e\" xs:type=\"xs:string\"/>", false),
            new Case("foreign-attribute", VerBoth, "<xs:element name=\"e\" xmlns:f=\"urn:f\" f:x=\"1\"/>", true),
            new Case("unknown-unqualified-attribute", VerBoth, "<xs:element name=\"e\" colour=\"red\"/>", false),
            new Case("id-not-ncname", VerBoth, "<xs:element name=\"e\" id=\"1a\"/>", false),
            new Case("id-duplicate", VerBoth, "<xs:element name=\"e\" id=\"x\"/><xs:element name=\"f\" id=\"x\"/>", false),
            new Case("id-distinct", VerBoth, "<xs:element name=\"e\" id=\"x\"/><xs:element name=\"f\" id=\"y\"/>", true),
            new Case("boolean-bad", VerBoth, "<xs:element name=\"e\" nillable=\"yes\"/>", false),
            new Case("boolean-numeric", VerBoth, "<xs:element name=\"e\" nillable=\"1\"/>", true),
            new Case("element-block-list", VerBoth, "<xs:element name=\"e\" block=\"list\"/>", false),
            new Case("element-block-ok", VerBoth, "<xs:element name=\"e\" block=\"substitution extension\"/>", true),
            new Case("element-final-substitution", VerBoth, "<xs:element name=\"e\" final=\"substitution\"/>", false),
            new Case("complextype-block-substitution", VerBoth, "<xs:complexType name=\"c\" block=\"substitution\"/>", false),
            new Case("complextype-final-all", VerBoth, "<xs:complexType name=\"c\" final=\"#all\"/>", true),
            new Case("simpletype-final-list-union", VerBoth, "<xs:simpleType name=\"s\" final=\"list union\"><xs:restriction base=\"xs:string\"/></xs:simpleType>", true),
            new Case("simpletype-final-extension-1.0", Ver10, "<xs:simpleType name=\"s\" final=\"extension\"><xs:restriction base=\"xs:string\"/></xs:simpleType>", false),
            new Case("simpletype-final-extension-1.1", Ver11, "<xs:simpleType name=\"s\" final=\"extension\"><xs:restriction base=\"xs:string\"/></xs:simpleType>", true),
            new Case("block-default-list", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" blockDefault=\"list\"/>", false),
            new Case("final-default-substitution", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" finalDefault=\"substitution\"/>", false),
            new Case("final-default-list", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" finalDefault=\"list union restriction\"/>", true),
            new Case("process-contents-bad", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:any processContents=\"never\"/></xs:sequence></xs:complexType>", false),
            new Case("use-bad", VerBoth, "<xs:complexType name=\"c\"><xs:attribute name=\"a\" use=\"sometimes\"/></xs:complexType>", false),
            new Case("form-bad", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" form=\"global\"/></xs:sequence></xs:complexType>", false),
            new Case("element-form-default-bad", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" elementFormDefault=\"yes\"/>", false),
            new Case("unknown-xs-element", VerBoth, "<xs:elephant name=\"e\"/>", false),
            new Case("ct-annotation-after-content", VerBoth, "<xs:complexType name=\"c\"><xs:sequence/><xs:annotation/></xs:complexType>", false),
            new Case("ct-two-annotations", VerBoth, "<xs:complexType name=\"c\"><xs:annotation/><xs:annotation/></xs:complexType>", false),
            new Case("ct-direct-element", VerBoth, "<xs:complexType name=\"c\"><xs:element name=\"a\"/></xs:complexType>", false),
            new Case("ct-attribute-beside-simplecontent", VerBoth, "<xs:complexType name=\"c\"><xs:simpleContent><xs:extension base=\"xs:string\"/></xs:simpleContent><xs:attribute name=\"a\"/></xs:complexType>", false),
            new Case("ct-simple-and-complex-content", VerBoth, "<xs:complexType name=\"c\"><xs:simpleContent><xs:extension base=\"xs:string\"/></xs:simpleContent><xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent></xs:complexType>", false),
            new Case("ct-content-and-group", VerBoth, "<xs:complexType name=\"c\"><xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent><xs:sequence/></xs:complexType>", false),
            new Case("ct-two-groups", VerBoth, "<xs:complexType name=\"c\"><xs:sequence/><xs:choice/></xs:complexType>", false),
            new Case("ct-attribute-before-group", VerBoth, "<xs:complexType name=\"c\"><xs:attribute name=\"a\"/><xs:sequence/></xs:complexType>", false),
            new Case("ct-ok", VerBoth, "<xs:complexType name=\"c\"><xs:annotation/><xs:sequence><xs:element name=\"a\"/></xs:sequence><xs:attribute name=\"b\"/><xs:anyAttribute/></xs:complexType>", true),
            new Case("sc-empty", VerBoth, "<xs:complexType name=\"c\"><xs:simpleContent/></xs:complexType>", false),
            new Case("sc-restrict-anytype-without-simpletype", VerBoth, "<xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"xs:anyType\"/></xs:simpleContent></xs:complexType>", false),
            new Case("sc-restrict-anytype-with-simpletype", VerBoth, "<xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"xs:anyType\"><xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>", true),
            new Case("sc-extension-of-element-only", VerBoth, "<xs:complexType name=\"b\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:complexType><xs:complexType name=\"c\"><xs:simpleContent><xs:extension base=\"b\"/></xs:simpleContent></xs:complexType>", false),
            new Case("sc-facet-after-attribute", VerBoth, "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:int\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"b\"><xs:attribute name=\"a\"/><xs:maxInclusive value=\"3\"/></xs:restriction></xs:simpleContent></xs:complexType>", false),
            new Case("sc-simpletype-after-attribute", VerBoth, "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:int\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"b\"><xs:attribute name=\"a\"/><xs:simpleType><xs:restriction base=\"xs:int\"/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>", false),
            new Case("sc-inline-type-not-derived", VerBoth, "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:decimal\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"b\"><xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>", false),
            new Case("sc-inline-type-derived", VerBoth, "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:decimal\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"c\"><xs:simpleContent><xs:restriction base=\"b\"><xs:simpleType><xs:restriction base=\"xs:integer\"/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>", true),
            new Case("sc-extension-of-final-simple", Ver11, "<xs:simpleType name=\"s\" final=\"extension\"><xs:restriction base=\"xs:string\"/></xs:simpleType><xs:complexType name=\"c\"><xs:simpleContent><xs:extension base=\"s\"/></xs:simpleContent></xs:complexType>", false),
            new Case("cc-empty", VerBoth, "<xs:complexType name=\"c\"><xs:complexContent/></xs:complexType>", false),
            new Case("cc-extension-of-simple-type", VerBoth, "<xs:complexType name=\"c\"><xs:complexContent><xs:extension base=\"xs:string\"/></xs:complexContent></xs:complexType>", false),
            new Case("cc-extension-of-simple-content", VerBoth, "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:string\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"c\"><xs:complexContent><xs:extension base=\"b\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>", false),
            new Case("cc-mixed-conflict-1.1", Ver11, "<xs:complexType name=\"c\" mixed=\"true\"><xs:complexContent mixed=\"false\"><xs:extension base=\"xs:anyType\"/></xs:complexContent></xs:complexType>", false),
            new Case("cc-mixed-agree", VerBoth, "<xs:complexType name=\"c\" mixed=\"true\"><xs:complexContent mixed=\"true\"><xs:extension base=\"xs:anyType\"/></xs:complexContent></xs:complexType>", true),
            new Case("cc-extend-mixed-element-only", VerBoth, "<xs:complexType name=\"b\" mixed=\"true\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:complexType><xs:complexType name=\"c\"><xs:complexContent><xs:extension base=\"b\"><xs:sequence><xs:element name=\"z\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>", false),
            new Case("cc-extend-mixed-empty", VerBoth, "<xs:complexType name=\"b\" mixed=\"true\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:complexType><xs:complexType name=\"c\"><xs:complexContent><xs:extension base=\"b\"/></xs:complexContent></xs:complexType>", true),
            new Case("cc-extend-element-only-mixed", VerBoth, "<xs:complexType name=\"b\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:complexType><xs:complexType name=\"c\" mixed=\"true\"><xs:complexContent><xs:extension base=\"b\"><xs:sequence><xs:element name=\"z\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>", false),
            new Case("attribute-in-sequence", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:attribute name=\"a\"/></xs:sequence></xs:complexType>", false),
            new Case("group-ref-missing", VerBoth, "<xs:complexType name=\"c\"><xs:group/></xs:complexType>", false),
            new Case("group-ref-unresolved", VerBoth, "<xs:complexType name=\"c\"><xs:group ref=\"nope\"/></xs:complexType>", false),
            new Case("group-ref-not-imported", VerBoth, "<xs:complexType name=\"c\" xmlns:o=\"urn:o\"><xs:group ref=\"o:g\"/></xs:complexType>", false),
            new Case("group-self-cycle", VerBoth, "<xs:group name=\"g\"><xs:sequence><xs:group ref=\"g\"/></xs:sequence></xs:group>", false),
            new Case("group-indirect-cycle", VerBoth, "<xs:group name=\"g\"><xs:sequence><xs:group ref=\"h\"/></xs:sequence></xs:group><xs:group name=\"h\"><xs:choice><xs:group ref=\"g\"/></xs:choice></xs:group>", false),
            new Case("group-ok", VerBoth, "<xs:group name=\"g\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:group><xs:complexType name=\"c\"><xs:sequence><xs:group ref=\"g\" maxOccurs=\"2\"/></xs:sequence></xs:complexType>", true),
            new Case("group-without-name", VerBoth, "<xs:group><xs:sequence/></xs:group>", false),
            new Case("group-two-compositors", VerBoth, "<xs:group name=\"g\"><xs:sequence/><xs:choice/></xs:group>", false),
            new Case("group-def-with-occurs", VerBoth, "<xs:group name=\"g\" maxOccurs=\"2\"><xs:sequence/></xs:group>", false),
            new Case("min-greater-than-max", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" minOccurs=\"3\" maxOccurs=\"2\"/></xs:sequence></xs:complexType>", false),
            new Case("max-occurs-bad", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" maxOccurs=\"many\"/></xs:sequence></xs:complexType>", false),
            new Case("min-occurs-negative", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" minOccurs=\"-1\"/></xs:sequence></xs:complexType>", false),
            new Case("all-in-sequence", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:all><xs:element name=\"a\"/></xs:all></xs:sequence></xs:complexType>", false),
            new Case("all-ref-in-sequence", VerBoth, "<xs:group name=\"g\"><xs:all><xs:element name=\"a\"/></xs:all></xs:group><xs:complexType name=\"c\"><xs:sequence><xs:group ref=\"g\"/></xs:sequence></xs:complexType>", false),
            new Case("all-max-two", VerBoth, "<xs:complexType name=\"c\"><xs:all maxOccurs=\"2\"><xs:element name=\"a\"/></xs:all></xs:complexType>", false),
            new Case("all-child-max-two-1.0", Ver10, "<xs:complexType name=\"c\"><xs:all><xs:element name=\"a\" maxOccurs=\"2\"/></xs:all></xs:complexType>", false),
            new Case("all-child-max-two-1.1", Ver11, "<xs:complexType name=\"c\"><xs:all><xs:element name=\"a\" maxOccurs=\"2\"/></xs:all></xs:complexType>", true),
            new Case("all-with-any-1.0", Ver10, "<xs:complexType name=\"c\"><xs:all><xs:any/></xs:all></xs:complexType>", false),
            new Case("all-with-any-1.1", Ver11, "<xs:complexType name=\"c\"><xs:all><xs:any/></xs:all></xs:complexType>", true),
            new Case("all-with-choice", VerBoth, "<xs:complexType name=\"c\"><xs:all><xs:choice/></xs:all></xs:complexType>", false),
            new Case("edc-same-name-different-type", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" type=\"xs:int\"/><xs:element name=\"a\" type=\"xs:string\"/></xs:sequence></xs:complexType>", false),
            new Case("edc-same-name-same-type", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" type=\"xs:int\"/><xs:element name=\"b\"/><xs:element name=\"a\" type=\"xs:int\"/></xs:sequence></xs:complexType>", true),
            new Case("edc-nested-group", VerBoth, "<xs:complexType name=\"c\"><xs:choice><xs:element name=\"a\" type=\"xs:int\"/><xs:sequence><xs:element name=\"a\" type=\"xs:date\"/></xs:sequence></xs:choice></xs:complexType>", false),
            new Case("local-element-ref-and-name", VerBoth, "<xs:element name=\"g\"/><xs:complexType name=\"c\"><xs:sequence><xs:element ref=\"g\" name=\"x\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-no-name", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element type=\"xs:string\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-ref-with-type", VerBoth, "<xs:element name=\"g\"/><xs:complexType name=\"c\"><xs:sequence><xs:element ref=\"g\" type=\"xs:string\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-ref-with-nillable", VerBoth, "<xs:element name=\"g\"/><xs:complexType name=\"c\"><xs:sequence><xs:element ref=\"g\" nillable=\"true\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-ref-unresolved", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element ref=\"g\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-type-and-inline", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" type=\"xs:string\"><xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:element></xs:sequence></xs:complexType>", false),
            new Case("local-element-abstract", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" abstract=\"true\"/></xs:sequence></xs:complexType>", false),
            new Case("local-element-subst-group", VerBoth, "<xs:element name=\"h\"/><xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" substitutionGroup=\"h\"/></xs:sequence></xs:complexType>", false),
            new Case("global-element-with-occurs", VerBoth, "<xs:element name=\"g\" minOccurs=\"0\"/>", false),
            new Case("global-element-with-ref", VerBoth, "<xs:element name=\"g\"/><xs:element ref=\"g\"/>", false),
            new Case("global-element-form", VerBoth, "<xs:element name=\"g\" form=\"qualified\"/>", false),
            new Case("element-default-and-fixed", VerBoth, "<xs:element name=\"g\" type=\"xs:string\" default=\"a\" fixed=\"a\"/>", false),
            new Case("element-default-not-of-type", VerBoth, "<xs:element name=\"g\" type=\"xs:int\" default=\"x\"/>", false),
            new Case("element-fixed-of-type", VerBoth, "<xs:element name=\"g\" type=\"xs:int\" fixed=\" 7 \"/>", true),
            new Case("element-default-element-only", VerBoth, "<xs:element name=\"g\" default=\"x\"><xs:complexType><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:complexType></xs:element>", false),
            new Case("element-default-mixed-emptiable", VerBoth, "<xs:element name=\"g\" default=\"x\"><xs:complexType mixed=\"true\"><xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/></xs:sequence></xs:complexType></xs:element>", true),
            new Case("element-id-default-1.0", Ver10, "<xs:element name=\"g\" type=\"xs:ID\" default=\"a\"/>", false),
            new Case("element-id-default-1.1", Ver11, "<xs:element name=\"g\" type=\"xs:ID\" default=\"a\"/>", true),
            new Case("local-tns-1.0", Ver10, Tns + "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" targetNamespace=\"urn:t\"/></xs:sequence></xs:complexType></xs:schema>", false),
            new Case("local-tns-outside-restriction-1.1", Ver11, Tns + "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" targetNamespace=\"urn:x\"/></xs:sequence></xs:complexType></xs:schema>", false),
            new Case("local-tns-with-form-1.1", Ver11, Tns + "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" targetNamespace=\"urn:t\" form=\"qualified\"/></xs:sequence></xs:complexType></xs:schema>", false),
            new Case("local-tns-same-1.1", Ver11, Tns + "<xs:complexType name=\"c\"><xs:sequence><xs:element name=\"a\" targetNamespace=\"urn:t\"/></xs:sequence></xs:complexType></xs:schema>", true),
            new Case("local-tns-in-restriction-1.1", Ver11, Tns + "<xs:complexType name=\"b\"><xs:sequence><xs:any namespace=\"##any\" processContents=\"lax\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:complexType name=\"c\"><xs:complexContent><xs:restriction base=\"t:b\"><xs:sequence><xs:element name=\"a\" targetNamespace=\"urn:x\"/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType></xs:schema>", true),
            new Case("local-attr-tns-with-form-1.1", Ver11, Tns + "<xs:complexType name=\"c\"><xs:attribute name=\"a\" targetNamespace=\"urn:t\" form=\"qualified\"/></xs:complexType></xs:schema>", false),
            new Case("wildcard-any-in-list", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:any namespace=\"##any urn:a\"/></xs:sequence></xs:complexType>", false),
            new Case("wildcard-other-in-list", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:any namespace=\"urn:a ##other\"/></xs:sequence></xs:complexType>", false),
            new Case("wildcard-list-ok", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:any namespace=\"urn:a ##local ##targetNamespace\"/></xs:sequence></xs:complexType>", true),
            new Case("wildcard-bad-keyword", VerBoth, "<xs:complexType name=\"c\"><xs:sequence><xs:any namespace=\"##foo\"/></xs:sequence></xs:complexType>", false),
            new Case("wildcard-ns-and-notns-1.1", Ver11, "<xs:complexType name=\"c\"><xs:sequence><xs:any namespace=\"urn:a\" notNamespace=\"urn:b\"/></xs:sequence></xs:complexType>", false),
        // No attribute of 1.0, but the W3C suite (s3_10_*) wants it obeyed there
        new Case("wildcard-notns-1.0", Ver10, "<xs:complexType name=\"c\"><xs:sequence><xs:any notNamespace=\"urn:b\"/></xs:sequence></xs:complexType>", true),
            new Case("wildcard-notns-keywords-1.1", Ver11, "<xs:complexType name=\"c\"><xs:sequence><xs:any notNamespace=\"##local ##targetNamespace urn:b\"/></xs:sequence></xs:complexType>", true),
            new Case("wildcard-notns-any-1.1", Ver11, "<xs:complexType name=\"c\"><xs:sequence><xs:any notNamespace=\"##any\"/></xs:sequence></xs:complexType>", false),
            new Case("wildcard-notqname-defined-1.1", Ver11, "<xs:complexType name=\"c\"><xs:sequence><xs:any notQName=\"##defined ##definedSibling\"/></xs:sequence></xs:complexType>", true),
            new Case("anyattribute-notqname-sibling-1.1", Ver11, "<xs:complexType name=\"c\"><xs:anyAttribute notQName=\"##definedSibling\"/></xs:complexType>", false),
            new Case("anyattribute-notqname-defined-1.1", Ver11, "<xs:complexType name=\"c\"><xs:anyAttribute notQName=\"##defined\"/></xs:complexType>", true),
            new Case("wildcard-notqname-bad-1.1", Ver11, "<xs:complexType name=\"c\"><xs:sequence><xs:any notQName=\"1x\"/></xs:sequence></xs:complexType>", false),
        // No attribute of 1.0, but the W3C suite (s3_10_*) wants it obeyed there
        new Case("wildcard-notqname-1.0", Ver10, "<xs:complexType name=\"c\"><xs:sequence><xs:any notQName=\"a\"/></xs:sequence></xs:complexType>", true),
            new Case("anyattribute-twice", VerBoth, "<xs:complexType name=\"c\"><xs:anyAttribute/><xs:anyAttribute/></xs:complexType>", false),
            new Case("anyattribute-before-attribute", VerBoth, "<xs:complexType name=\"c\"><xs:anyAttribute/><xs:attribute name=\"a\"/></xs:complexType>", false),
            new Case("attr-default-and-fixed", VerBoth, "<xs:attribute name=\"a\" default=\"x\" fixed=\"x\"/>", false),
            new Case("attr-default-required", VerBoth, "<xs:complexType name=\"c\"><xs:attribute name=\"a\" default=\"x\" use=\"required\"/></xs:complexType>", false),
            new Case("attr-fixed-required", VerBoth, "<xs:complexType name=\"c\"><xs:attribute name=\"a\" fixed=\"x\" use=\"required\"/></xs:complexType>", true),
            new Case("attr-ref-and-type", VerBoth, "<xs:attribute name=\"g\"/><xs:complexType name=\"c\"><xs:attribute ref=\"g\" type=\"xs:string\"/></xs:complexType>", false),
            new Case("attr-ref-and-name", VerBoth, "<xs:attribute name=\"g\"/><xs:complexType name=\"c\"><xs:attribute ref=\"g\" name=\"h\"/></xs:complexType>", false),
            new Case("attr-ref-unresolved", VerBoth, "<xs:complexType name=\"c\"><xs:attribute ref=\"nope\"/></xs:complexType>", false),
            new Case("attr-no-name", VerBoth, "<xs:complexType name=\"c\"><xs:attribute type=\"xs:string\"/></xs:complexType>", false),
            new Case("attr-type-and-inline", VerBoth, "<xs:attribute name=\"a\" type=\"xs:string\"><xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:attribute>", false),
            new Case("attr-complex-type", VerBoth, "<xs:complexType name=\"ct\"/><xs:attribute name=\"a\" type=\"ct\"/>", false),
            new Case("attr-name-xmlns", VerBoth, "<xs:attribute name=\"xmlns\"/>", false),
            new Case("attr-tns-xsi", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"http://www.w3.org/2001/XMLSchema-instance\"><xs:attribute name=\"foo\"/></xs:schema>", false),
            new Case("attr-default-not-of-type", VerBoth, "<xs:attribute name=\"a\" type=\"xs:boolean\" default=\"maybe\"/>", false),
            new Case("attr-global-use", VerBoth, "<xs:attribute name=\"a\" use=\"optional\"/>", false),
            new Case("attr-duplicate-use", VerBoth, "<xs:complexType name=\"c\"><xs:attribute name=\"a\"/><xs:attribute name=\"a\"/></xs:complexType>", false),
            new Case("attr-duplicate-via-group", VerBoth, "<xs:attributeGroup name=\"g\"><xs:attribute name=\"a\"/></xs:attributeGroup><xs:complexType name=\"c\"><xs:attribute name=\"a\"/><xs:attributeGroup ref=\"g\"/></xs:complexType>", false),
            new Case("attr-use-fixed-vs-decl-fixed", VerBoth, "<xs:attribute name=\"g\" type=\"xs:string\" fixed=\"x\"/><xs:complexType name=\"c\"><xs:attribute ref=\"g\" fixed=\"y\"/></xs:complexType>", false),
            new Case("two-id-attributes-1.0", Ver10, "<xs:complexType name=\"c\"><xs:attribute name=\"a\" type=\"xs:ID\"/><xs:attribute name=\"b\" type=\"xs:ID\"/></xs:complexType>", false),
            new Case("two-id-attributes-1.1", Ver11, "<xs:complexType name=\"c\"><xs:attribute name=\"a\" type=\"xs:ID\"/><xs:attribute name=\"b\" type=\"xs:ID\"/></xs:complexType>", true),
            new Case("id-attribute-fixed-1.0", Ver10, "<xs:attribute name=\"a\" type=\"xs:ID\" fixed=\"x\"/>", false),
            new Case("attrgroup-unresolved", VerBoth, "<xs:complexType name=\"c\"><xs:attributeGroup ref=\"nope\"/></xs:complexType>", false),
            new Case("attrgroup-cycle-1.0", Ver10, "<xs:attributeGroup name=\"g\"><xs:attributeGroup ref=\"h\"/></xs:attributeGroup><xs:attributeGroup name=\"h\"><xs:attributeGroup ref=\"g\"/></xs:attributeGroup>", false),
            new Case("attrgroup-element-child", VerBoth, "<xs:attributeGroup name=\"g\"><xs:element name=\"e\"/></xs:attributeGroup>", false),
            new Case("st-no-derivation", VerBoth, "<xs:simpleType name=\"s\"/>", false),
            new Case("st-two-derivations", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:string\"/><xs:list itemType=\"xs:int\"/></xs:simpleType>", false),
            new Case("st-restriction-base-and-inline", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:string\"><xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:restriction></xs:simpleType>", false),
            new Case("st-restriction-neither", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction/></xs:simpleType>", false),
            new Case("st-list-both", VerBoth, "<xs:simpleType name=\"s\"><xs:list itemType=\"xs:int\"><xs:simpleType><xs:restriction base=\"xs:int\"/></xs:simpleType></xs:list></xs:simpleType>", false),
            new Case("st-list-neither", VerBoth, "<xs:simpleType name=\"s\"><xs:list/></xs:simpleType>", false),
            new Case("st-list-of-list", VerBoth, "<xs:simpleType name=\"l\"><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:simpleType name=\"s\"><xs:list itemType=\"l\"/></xs:simpleType>", false),
            new Case("st-union-neither", VerBoth, "<xs:simpleType name=\"s\"><xs:union/></xs:simpleType>", false),
            new Case("st-union-ok", VerBoth, "<xs:simpleType name=\"s\"><xs:union memberTypes=\"xs:int\"><xs:simpleType><xs:restriction base=\"xs:date\"/></xs:simpleType></xs:union></xs:simpleType>", true),
            new Case("st-restrict-complex", VerBoth, "<xs:complexType name=\"ct\"/><xs:simpleType name=\"s\"><xs:restriction base=\"ct\"/></xs:simpleType>", false),
            new Case("st-restrict-anysimpletype", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:anySimpleType\"/></xs:simpleType>", false),
            new Case("st-restrict-final", VerBoth, "<xs:simpleType name=\"b\" final=\"restriction\"><xs:restriction base=\"xs:string\"/></xs:simpleType><xs:simpleType name=\"s\"><xs:restriction base=\"b\"/></xs:simpleType>", false),
            new Case("st-list-of-final", VerBoth, "<xs:simpleType name=\"b\" final=\"list\"><xs:restriction base=\"xs:string\"/></xs:simpleType><xs:simpleType name=\"s\"><xs:list itemType=\"b\"/></xs:simpleType>", false),
            new Case("st-union-of-final", VerBoth, "<xs:simpleType name=\"b\" final=\"union\"><xs:restriction base=\"xs:string\"/></xs:simpleType><xs:simpleType name=\"s\"><xs:union memberTypes=\"b\"/></xs:simpleType>", false),
            new Case("st-self-cycle", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"s\"/></xs:simpleType>", false),
            new Case("st-union-cycle", Ver11, "<xs:simpleType name=\"s\"><xs:union memberTypes=\"u\"/></xs:simpleType><xs:simpleType name=\"u\"><xs:union memberTypes=\"s\"/></xs:simpleType>", false),
            new Case("st-local-with-name", VerBoth, "<xs:element name=\"e\"><xs:simpleType name=\"s\"><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:element>", false),
            new Case("st-global-without-name", VerBoth, "<xs:simpleType><xs:restriction base=\"xs:string\"/></xs:simpleType>", false),
            new Case("ct-type-cycle", VerBoth, "<xs:complexType name=\"a\"><xs:complexContent><xs:extension base=\"b\"/></xs:complexContent></xs:complexType><xs:complexType name=\"b\"><xs:complexContent><xs:extension base=\"a\"/></xs:complexContent></xs:complexType>", false),
            new Case("duplicate-global-type", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:string\"/></xs:simpleType><xs:complexType name=\"s\"/>", false),
            new Case("duplicate-global-element", VerBoth, "<xs:element name=\"e\"/><xs:element name=\"e\"/>", false),
            new Case("subst-type-not-derived", VerBoth, "<xs:element name=\"h\" type=\"xs:int\"/><xs:element name=\"m\" substitutionGroup=\"h\" type=\"xs:date\"/>", false),
            new Case("subst-type-derived", VerBoth, "<xs:element name=\"h\" type=\"xs:decimal\"/><xs:element name=\"m\" substitutionGroup=\"h\" type=\"xs:int\"/>", true),
            new Case("subst-type-inherited", VerBoth, "<xs:element name=\"h\" type=\"xs:int\"/><xs:element name=\"m\" substitutionGroup=\"h\"/>", true),
            new Case("subst-head-final-extension", VerBoth, "<xs:complexType name=\"b\"/><xs:complexType name=\"d\"><xs:complexContent><xs:extension base=\"b\"><xs:sequence><xs:element name=\"z\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>\n" +
            "		  <xs:element name=\"h\" type=\"b\" final=\"extension\"/><xs:element name=\"m\" substitutionGroup=\"h\" type=\"d\"/>", false),
            new Case("subst-head-final-restriction-ok", VerBoth, "<xs:complexType name=\"b\"/><xs:complexType name=\"d\"><xs:complexContent><xs:extension base=\"b\"><xs:sequence><xs:element name=\"z\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>\n" +
            "		  <xs:element name=\"h\" type=\"b\" final=\"restriction\"/><xs:element name=\"m\" substitutionGroup=\"h\" type=\"d\"/>", true),
            new Case("subst-cycle", VerBoth, "<xs:element name=\"a\" substitutionGroup=\"b\"/><xs:element name=\"b\" substitutionGroup=\"a\"/>", false),
        // A missing component (§5.3; the suite's missing001)
        new Case("subst-unresolved-head-1.0", Ver10, "<xs:element name=\"a\" substitutionGroup=\"nope\"/>", true),
            new Case("subst-unresolved-head-1.1", Ver11, "<xs:element name=\"a\" substitutionGroup=\"nope\"/>", false),
            new Case("subst-multiple-heads-1.0", Ver10, "<xs:element name=\"h1\"/><xs:element name=\"h2\"/><xs:element name=\"m\" substitutionGroup=\"h1 h2\"/>", false),
            new Case("subst-multiple-heads-1.1", Ver11, "<xs:element name=\"h1\"/><xs:element name=\"h2\"/><xs:element name=\"m\" substitutionGroup=\"h1 h2\"/>", true),
            new Case("identity-duplicate-name", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:key name=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\".\"/></xs:key><xs:unique name=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\".\"/></xs:unique></xs:element>", false),
            new Case("identity-keyref-unresolved", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:keyref name=\"r\" refer=\"nope\"><xs:selector xpath=\"a\"/><xs:field xpath=\".\"/></xs:keyref></xs:element>", false),
            new Case("identity-keyref-field-count", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:key name=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\".\"/></xs:key><xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\".\"/><xs:field xpath=\"@x\"/></xs:keyref></xs:element>", false),
            new Case("identity-selector-attribute", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:key name=\"k\"><xs:selector xpath=\"a/@x\"/><xs:field xpath=\".\"/></xs:key></xs:element>", false),
            new Case("identity-field-bad-xpath", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:key name=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\"../b\"/></xs:key></xs:element>", false),
            new Case("identity-no-field", VerBoth, "<xs:element name=\"e\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "		  <xs:key name=\"k\"><xs:selector xpath=\"a\"/></xs:key></xs:element>", false),
            new Case("notation-ok", VerBoth, "<xs:notation name=\"n\" public=\"p\"/><xs:simpleType name=\"s\"><xs:restriction base=\"xs:NOTATION\"><xs:enumeration value=\"n\"/></xs:restriction></xs:simpleType>", true),
            new Case("notation-without-ids", VerBoth, "<xs:notation name=\"n\"/>", false),
            new Case("notation-direct-use", VerBoth, "<xs:element name=\"e\" type=\"xs:NOTATION\"/>", false),
            new Case("notation-enum-undeclared", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:NOTATION\"><xs:enumeration value=\"nope\"/></xs:restriction></xs:simpleType>", false),
            new Case("notation-no-enumeration", VerBoth, "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:NOTATION\"/></xs:simpleType><xs:element name=\"e\" type=\"s\"/>", false)
  };

    [TestMethod]

    public void TestSchemaRepresentation()
    {
        Tally tally = XsdTestSupport.RunCases(Cases, null, true);
        tally.Finish("schema representation");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
        // The loader decides the bulk of these without the later phases
        Assert.IsTrue(tally.decided > 150);
    }
}
