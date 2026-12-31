# XSD (`xsdtests`): the accepted failing cases

`XsdConformanceTest` runs the W3C XML Schema test suite for XSD 1.0 and 1.1 and writes the failing cases of a run to
`xsd-fails-1.0.txt` and `xsd-fails-1.1.txt` in the output folder of the tests. This file names the failing cases it accepts, each
in backticks in a heading under the section of its version, with its status and reason. Any failing case of a version that its
section does not name fails the test, so a regression is loud and a newly accepted failure needs a written reason. Remove an entry
when its case passes.

* XSD 1.0: 39,396 of 39,401 applicable cases pass, 5 fail, nothing is unsupported.
* XSD 1.1: 41,596 of 41,600 applicable cases pass, 4 fail, nothing is unsupported.

The list equals the one of phoxtrot (`docs/accepted-failures/xsd-native.md` there), whose entries are go-xslt's documented
failures with the same reasons, plus `s3_4_2_4si03s`. The XSD 1.1 denominator includes the 47 cases of the `full-xpath-in-CTA`
test groups, which apply because type alternatives are evaluated with the full XPath engine.

## XSD 1.0

### `particlesZ001.i`
**Status:** Accepted (suite contradiction).
The schema is expected to be invalid, but the valid twin test in the same `schemaTest` needs the opposite reading of
the RecurseAsIfGroup rule. The validator follows the reading the suite needs elsewhere (a wrapper group keeps the
occurrence range only when the base group repeats without bound, see `XsdRestrictionChecker`). Changing it is a net
loss of one case.

### `particlesZ023`, `particlesZ024`, `groupH021v`
**Status:** Accepted (suite contradiction).
A choice restricted by dropping branches. The same mapping with element branches is expected *valid* by the
version-independent tests `particlesT003`, `particlesT005` and `particlesT006`. No XSD 1.0 clause makes these three
invalid and those three valid.

### `idB005`
**Status:** Accepted.
The only defect a processor can detect is a type reference with the wrong letter case (`keyinfo` instead of
`keyInfo`). The broader rule that would reject it (schema-wide uniqueness of `@id`) is refuted by about 20 valid
cross-document tests.

## XSD 1.1

### `all308.xsd`
**Status:** Accepted (questioned in the suite).
Expected invalid; the suite's own description reads "Currently invalid, but see bug 6202 against the spec".

### `particlesZ033_g`
**Status:** Accepted.
Expected invalid, but no XSD 1.1 rule it violates can be found: XSD 1.1 allows the competition between an element and a
wildcard that would make it invalid in 1.0.

### `s3_4_2_4si03s`
**Status:** Accepted (the specification decides).
Expected invalid for a circle of attribute group references that includes the `defaultAttributes` group, with a
type that refers to a group of the circle.
XSD 1.1 allows such circles (Structures 1.1 section 3.6.2.1: all attribute groups of the circle are included), so the
type and the default group carry the same attribute use, and ct-props-correct.4 only forbids two distinct attribute
declarations with one name.
The test predates that change (its description calls the circle an error, the XSD 1.0 rule).
go-xslt keeps an error for exactly this shape (a group circle), which is no rule of the specification.

### `ste110.i`
**Status:** Accepted (deliberate price).
XSD 1.1 forbids every circular union (`cos-no-circular-unions`; the suite's `simple017`, `simple020` and others).
`ste110.i` expects one such cycle to be accepted, and its valid twin is excluded as queried.
