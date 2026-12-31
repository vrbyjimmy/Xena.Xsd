[![License: Apache 2.0](https://img.shields.io/badge/license-Apache--2.0-blue)](https://www.apache.org/licenses/LICENSE-2.0) [![NuGet: Xena.Xsd](https://img.shields.io/nuget/v/Xena.Xsd?label=Xena.Xsd)](https://www.nuget.org/packages/Xena.Xsd)

# Xena.Xsd

**A native C# implementation of W3C XML Schema (XSD) 1.1 and 1.0 validation for .NET.**

.NET's built-in `System.Xml.Schema` validates XSD 1.0 only. Xena.Xsd also validates XSD 1.1: assertions (`xs:assert`), conditional type assignment (`xs:alternative`), open content, `xs:override`, the new data types and facets, and more. It runs on the XPath 3.1 engine [Xena.XPath](https://github.com/vrbyjimmy/Xena.XPath) and is pure managed code.

---

## Key features

*   **XSD 1.1 and 1.0:** you choose the version for each schema. Both are checked against the W3C test suite, see [Conformance](#conformance).
*   **XSD 1.1 features:** assertions on complex and simple types, conditional type assignment with the full XPath 3.1, open content and default attributes, `xs:override`, `xs:error`, the identity constraints with `@ref`, the date and time types with an explicit time zone, `xs:anyAtomicType`, conditional inclusion (`vc:minVersion` and the others).
*   **Every error, with its place:** a validation reports all errors in document order, each with its line, column, the code of the rule it breaks (`cvc-complex-type.2.4`, ...), its message and the path of the node.
*   **Schema-aware XPath:** validation annotates a tree of Xena.XPath with its types, so `data()`, `instance of` and `element(*, T)` see them. `XsdSchemaProvider` is the schema processor Xena.XPath looks for.
*   **The component model:** `XsdSchema.View` gives read-only access to the elements, types, attributes, groups and facets of a compiled schema, and an assessment gives the type of every element and attribute of an instance.
*   **Safe by default:** no network access ever (a location of another scheme than `file:` is read as unavailable), file reads can be confined to folders, patterns are matched in time linear in the value, and input nested too deep is refused instead of overflowing the stack.
*   **Compile once, validate many times:** an `XsdSchema` is immutable and can be used from several threads.

---

## Installation

Xena.Xsd needs .NET 11.

```bash
dotnet add package Xena.Xsd
```

## Quick start

```csharp
using Xena.XPath.Context; // XsdVersion
using Xena.Xsd;

const string orderXsd = """
    <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
      <xs:element name="order">
        <xs:complexType>
          <xs:sequence>
            <xs:element name="item" maxOccurs="unbounded">
              <xs:complexType>
                <xs:attribute name="price" type="xs:decimal" use="required"/>
              </xs:complexType>
            </xs:element>
          </xs:sequence>
          <xs:attribute name="total" type="xs:decimal" use="required"/>
          <xs:assert test="@total = sum(item/@price)"/>
        </xs:complexType>
      </xs:element>
    </xs:schema>
    """;

var schema = XsdSchema.Compile([XsdSchemaSource.OfText(orderXsd, null)], XsdVersion.V11, null);

var result = schema.ValidateText("<order total='31'><item price='10'/><item price='abc'/></order>");
Console.WriteLine(result.Valid); // False
foreach (var error in result.Errors)
{
    // 1:2 cvc-assertion: assertion failed on order
    // 1:38 cvc-datatype-valid: "abc" is not a valid xs:decimal
    Console.WriteLine($"{error.Line}:{error.Column} {error.Code}: {error.Message}");
}
```

An invalid schema throws `XsdInvalidException` with the rule it breaks; compiled as `XsdVersion.V10`, the schema above is refused, as XSD 1.0 has no assertions. `XsdUnsupportedException` means no verdict: the input needs more than the validator can do (for example a nesting deeper than its limits).

### Conditional type assignment

The type of an element can depend on its attributes:

```csharp
const string xsd = """
    <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
      <xs:complexType name="amount">
        <xs:simpleContent>
          <xs:extension base="xs:decimal">
            <xs:attribute name="unit" type="xs:string"/>
          </xs:extension>
        </xs:simpleContent>
      </xs:complexType>
      <xs:complexType name="pieces">
        <xs:simpleContent>
          <xs:restriction base="amount">
            <xs:fractionDigits value="0"/>
          </xs:restriction>
        </xs:simpleContent>
      </xs:complexType>
      <xs:element name="amount" type="amount">
        <xs:alternative test="@unit = 'pieces'" type="pieces"/>
      </xs:element>
    </xs:schema>
    """;
var schema = XsdSchema.Compile([XsdSchemaSource.OfText(xsd, null)], XsdVersion.V11, null);

schema.ValidateText("<amount unit='kg'>2.5</amount>").Valid;     // true
schema.ValidateText("<amount unit='pieces'>2.5</amount>").Valid; // false
```

### Files and options

```csharp
var options = new XsdCompileOptions().SetFileAccess(XsdFileAccess.ConfinedTo("schemas"));
var schema = XsdSchema.CompileFiles(["schemas/order.xsd"], XsdVersion.V11, options);

var result = schema.Validate("order.xml", new XsdValidationOptions().SetMaxErrors(10));
```

The included, imported, redefined and overridden documents are read from local files only: by default any local file, with `XsdFileAccess.ConfinedTo` only those in the folders given. `XsdValidationOptions` also sets the preferred language of the messages (`SetLanguage`) and whether the `xsi:schemaLocation` hints of an instance are followed (`SetFollowSchemaLocationHints`, off by default).

### Schema-aware XPath

```csharp
using Xena.XPath;
using Xena.XPath.Xdm;

var set = XsdSchemaProvider.CreateSchemaSet(schema);
var document = XdmParser.Parse("<order total='30.5'><item price='10'/><item price='20.5'/></order>");
set.ValidateDocument(document); // throws XdmValidationException if the document is not valid

var xpath = XPathCompiler.Compile("sum(//item/@price) instance of xs:decimal",
    new StaticContext().SetSchemaSet(set));
xpath.EvaluateEffectiveBooleanValue(xpath.CreateDynamicContext().WithFocus(document, 1, 1)); // true
```

Without the schema the prices are untyped and their sum is an `xs:double`. `XdmSchemaSupport` of Xena.XPath finds `XsdSchemaProvider` by itself when Xena.Xsd is referenced.

### The component model

```csharp
var order = schema.View.GetElement(new XsdName("", "order"));
Console.WriteLine(order!.Type.IsSimple); // False
```

`schema.AssessText` and `schema.AssessNode` give, besides the verdict, the type and declaration of every element and attribute of the instance.

---

## Conformance

The tests run the [W3C XML Schema test suite](https://github.com/w3c/xsdtests) at a fixed commit, for both versions:

*   **XSD 1.0:** 39,396 of the 39,401 applicable cases pass (99.99 %), 5 fail, none is unsupported.
*   **XSD 1.1:** 41,596 of the 41,600 applicable cases pass (99.99 %), 4 fail, none is unsupported.

No case is without a verdict. Each failing case is a contradiction of the suite or a verdict the specification does not support; each is named with its reason in [xsd-accepted-failures.md](https://github.com/vrbyjimmy/Xena.Xsd/blob/main/Xena.Xsd.Tests/Conformance/xsd-accepted-failures.md), and any other failing case fails the tests.

## Building

```bash
dotnet build -c Release
dotnet test -c Release
```

The Release build also creates the NuGet package in `Xena.Xsd/bin/Release`. The first test run downloads the W3C suite (about 5 MB) into the local cache folder; set `XSDTESTS_DIR` to use your own copy. To build against a local checkout of Xena.XPath instead of its package, add `-p:XenaXPathProject=<path of Xena.XPath.csproj>`.

## Origin and license

Xena.Xsd is licensed under the [Apache License 2.0](https://github.com/vrbyjimmy/Xena.Xsd/blob/main/LICENSE).

It is a .NET port of the XML Schema validator of [phoxtrot](https://github.com/phax/phoxtrot) by Philip Helger, which is itself largely a Java port of [go-xslt](https://github.com/tim-riep/go-xslt) by Tim Riep. Thank you both. The full notices are in [NOTICE](https://github.com/vrbyjimmy/Xena.Xsd/blob/main/NOTICE).
