// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// The whole-schema component checks of go-xslt <code>structure.go</code> (element declarations
/// consistent, xs:all placement, derivation of content and attributes, substitution groups, cycles,
/// identity-constraint names). The particle-restriction and UPA algorithms they call are phase V4
/// (<c>XsdRestrictionChecker</c>, <c>XsdUpa</c>). Every walk over input-controlled structure is
/// iterative or bounded.
/// </summary>
sealed class XsdComponentChecks
{
    /// <summary>Maximum number of derivation steps followed by .typeRestrictsFrom.</summary>
    private const int MaxChain = 64;

    private readonly XsdCompiler c;

    /// <summary>One entry of the XSD 1.1 consistency table.</summary>
    private sealed record EdcEntry(object Sig, int Alts, XsdElementDecl Decl)
    {}

    internal XsdComponentChecks(XsdCompiler compiler)
    {
        this.c = compiler;
    }

    /// <summary>Push the particles of a group in reverse, so that they pop in order.</summary>
    private static void PushReversed(List<XsdParticle> stack, List<XsdParticle> particles)
    {
        for (int i = particles.Count - 1; i >= 0; i--)
            stack.Add(particles[i]);
    }

    /// <summary>
    /// go-xslt <code>typeTablesEquivalent</code>: equivalent XSD 1.1 {type table}s (same alternatives,
    /// pairwise identical test text and equal type: the same built-in type, the same named type or the
    /// same anonymous type component; XSD 1.1 Part 1 appendix F "equivalent type table").
    /// </summary>
    internal static bool TypeTablesEquivalent(XsdElementDecl a, XsdElementDecl b)
    {
        if (a.alternatives.Count != b.alternatives.Count)
            return false;
        for (int i = 0; i < a.alternatives.Count; ++i)
        {
            XsdTypeAlternative x = a.alternatives[i];
            XsdTypeAlternative y = b.alternatives[i];
            if (!x.rawTest.Equals(y.rawTest) || !TypeSignature(x.type).Equals(TypeSignature(y.type)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Record one element declaration of a content model for the XSD 1.1 cos-element-consistent check
    /// (XSD 1.1 Structures section 3.8.6.3): the entry for the name keeps the
    /// signature and the number of type alternatives. If the name was
    /// already recorded with a different signature or a different number of alternatives, the
    /// declarations are inconsistent. The entry is replaced in any case, so the last declaration seen
    /// for a name is the one remembered.
    /// </summary>
    private static void AddEdc(OrderedDictionary<XsdName, EdcEntry> sigs, XsdName name, XsdElementDecl decl)
    {
        object sig = TypeSignature(decl.type);
        int alts = decl.alternatives.Count;
        EdcEntry? prev = sigs.Get(name);
        if (prev != null && (!prev.Sig.Equals(sig) || prev.Alts != alts))
            throw XsdCompiler.Invalid("cos-element-consistent", "inconsistent element declarations for " + name + " in one content model");
        sigs[name] = new EdcEntry(sig, alts, decl);
    }

    /// <summary>
    /// go-xslt <code>checkElementConsistency11</code>: the XSD 1.1 half of cos-element-consistent -
    /// substitution members (abstract ones included) take part, and a non-skip wildcard admitting a
    /// local declaration's name requires equivalent type tables of the local and the global
    /// declaration.
    /// </summary>
    private void CheckElementConsistency11(XsdParticle? root)
    {
        if (root == null)
            return;
        XsdSchema? schema = this.c.schema;
        OrderedDictionary<XsdName, EdcEntry> sigs = new();
        List<XsdWildcard> wCs = new();
        HashSet<XsdModelGroup> seen = new();
        List<XsdParticle> stack = new();
        stack.Add(root);
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.term is XsdElementDecl decl)
            {
                AddEdc(sigs, decl.name, decl);
                if (schema!.elements.Get(decl.name) == decl)
                {
                    // Substitution members take part, abstract ones included
                    HashSet<XsdName> seenMembers = new();
                    List<XsdName> heads = new();
                    heads.Add(decl.name);
                    while (heads.Count != 0)
                    {
                        XsdName head = heads.RemoveLast();
                        foreach (var member in schema.SubstMembersOf(head))
                            if (seenMembers.Add(member.name))
                            {
                                AddEdc(sigs, member.name, member);
                                heads.Add(member.name);
                            }
                    }
                }
            }
            else
                if (p.term is XsdWildcard wc)
                    wCs.Add(wc);
                else
                    if (p.term is XsdModelGroup mg && seen.Add(mg))
                        PushReversed(stack, mg.particles);
        }
        foreach (var wc in wCs)
        {
            if (XsdWildcard.ProcessSkip.Equals(wc.process))
                continue;
            foreach (var entry in sigs)
            {
                if (!wc.Matches(entry.Key))
                    continue;
                XsdElementDecl? global = schema!.elements.Get(entry.Key);
                if (global == null || global == entry.Value.Decl)
                    continue;
                if (!TypeTablesEquivalent(entry.Value.Decl, global))
                    throw XsdCompiler.Invalid("cos-element-consistent", "element " +
                        entry.Key +
                        ": type table differs from the global declaration a wildcard match would be assessed against");
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkContentBaseKind</code>: src-ct.1/2, the derivation rules about what a
    /// derivation may take as its base (run as a post-pass, when forward-referenced bases are
    /// complete).
    /// </summary>
    private void CheckContentBaseKind(XsdComplexType ct)
    {
        if (ct.baseType == null)
            return;
        XsdSchema? schema = this.c.schema;
        if (ct.kind != XsdContentKind.Simple)
        {
            // src-ct.1: a complexContent derivation must start from a complex type
            if (ct.baseType is XsdSimpleType && ct.derivation.Length != 0)
                throw XsdCompiler.Invalid("src-ct.1", "a complexContent derivation requires a complex-type base");
            if (ct.baseType is XsdComplexType b)
            {
                // derivation-ok-restriction 5.2/5.3: a complexContent restriction of a
                // simple-content base
                if (XsdDerivation.Restriction.Equals(ct.derivation) && b.kind == XsdContentKind.Simple)
                    throw XsdCompiler.Invalid("derivation-ok-restriction.5.2", "a complexContent restriction cannot derive from the simple-content type " +
                        b.name);
                // cos-ct-extends 1.4.2.2: a complexContent extension of a
                // simple-content base may only add attributes (1.1: not even that)
                if (XsdDerivation.Extension.Equals(ct.derivation) &&
                    b.kind == XsdContentKind.Simple &&
                    (!IsEmptyAsWritten(ct.particle) || this.c.IsXsd11))
                    throw XsdCompiler.Invalid("cos-ct-extends.1.4.2.2", "an extension of the simple-content type " +
                        b.name +
                        " cannot add element content");
                // cos-ct-extends.1.4.3.2.2.1: an extension may not change mixedness
                if (XsdDerivation.Extension.Equals(ct.derivation) &&
                    !b.IsAnyType &&
                    (b.kind == XsdContentKind.Mixed || !IsEmptyParticle(schema!.EffectiveParticle(b))))
                {
                    bool derivedMixed = ct.kind == XsdContentKind.Mixed;
                    bool baseMixed = b.kind == XsdContentKind.Mixed;
                    if (!IsEmptyParticle(ct.particle) && derivedMixed != baseMixed)
                        throw XsdCompiler.Invalid("cos-ct-extends.1.4.3.2.2.1", "an extension may not change the mixedness of " + b.name);
                    // Declaring mixed over an element-only base with an empty body is
                    // not allowed either
                    if (IsEmptyParticle(ct.particle) && derivedMixed && !baseMixed)
                        throw XsdCompiler.Invalid("cos-ct-extends.1.4.3.2.2.1", "an extension may not change the mixedness of " + b.name);
                }
                // derivation-ok-restriction 5.4.1.2, one direction: a mixed restriction
                // requires a mixed base
                if (XsdDerivation.Restriction.Equals(ct.derivation) &&
                    !b.IsAnyType &&
                    ct.kind == XsdContentKind.Mixed &&
                    b.kind != XsdContentKind.Mixed)
                    throw XsdCompiler.Invalid("derivation-ok-restriction.5.4.1.2", "a mixed restriction requires a mixed base (" + b.name + ")");
            }
            return;
        }
        if (ct.baseType is XsdComplexType bct)
        {
            if (bct.kind == XsdContentKind.Simple)
                return;
            // src-ct.2.1.2: a restriction may also start from a mixed complex type
            // whose particle is emptiable
            if (XsdDerivation.Restriction.Equals(ct.derivation) &&
                bct.kind == XsdContentKind.Mixed &&
                ParticleEmptiable(schema!.EffectiveParticle(bct), 0))
                return;
            throw XsdCompiler.Invalid("src-ct.2.1", "simpleContent base " + bct.name + " does not have simple content");
        }
        if (ct.baseType is XsdSimpleType && XsdDerivation.Restriction.Equals(ct.derivation))
            throw XsdCompiler.Invalid("src-ct.2.1", "a simpleContent restriction requires a complex-type base");
    }

    /// <summary>go-xslt <code>checkAllPlacement</code>: the placement half of cos-all-limited.</summary>
    private void CheckAllPlacement(XsdComplexType ct)
    {
        XsdParticle? root = ct.particle;
        if (root == null)
            return;
        if (root.term is XsdModelGroup rootMG && rootMG.compositor == XsdCompositor.All)
        {
            bool maxOK = root.max == 1 || (!this.c.IsXsd10 && root.max == 0);
            if (!maxOK || root.min > 1)
                throw XsdCompiler.Invalid("cos-all-limited.2", "an xs:all group must have minOccurs 0 or 1 and maxOccurs 1");
        }
        HashSet<XsdModelGroup> seen = new();
        // Stack of (particle, parent group) pairs
        List<XsdParticle> stack = new();
        List<XsdModelGroup?> parents = new();
        stack.Add(root);
        parents.Add(null);
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            XsdModelGroup? parent = parents.RemoveLast();
            if (!(p.term is XsdModelGroup mg) || !seen.Add(mg))
                continue;
            if (parent != null)
            {
                if (this.c.IsXsd10)
                {
                    if (mg.compositor == XsdCompositor.All)
                        throw XsdCompiler.Invalid("cos-all-limited.1", "an xs:all group must be the whole content model");
                }
                else
                    if (parent.compositor == XsdCompositor.All)
                    {
                        // 1.1: inside an xs:all only a 1..1 reference to another all group
                        if (mg.compositor != XsdCompositor.All)
                            throw XsdCompiler.Invalid("cos-all-limited.1", "a sequence/choice group may not appear inside an xs:all");
                        if (p.min != 1 || p.max != 1)
                            throw XsdCompiler.Invalid("cos-all-limited.1", "an xs:all inside an xs:all must have minOccurs and maxOccurs 1");
                    }
                    else
                        if (mg.compositor == XsdCompositor.All)
                            throw XsdCompiler.Invalid("cos-all-limited.1", "an xs:all group must be the whole content model");
            }
            for (int i = mg.particles.Count - 1; i >= 0; i--)
            {
                stack.Add(mg.particles[i]);
                parents.Add(mg);
            }
        }
    }

    /// <summary>go-xslt <code>checkAllLimited</code>: the extension half of cos-all-limited.</summary>
    private void CheckAllLimited(XsdComplexType ct)
    {
        if (!XsdDerivation.Extension.Equals(ct.derivation))
            return;
        if (!(ct.baseType is XsdComplexType @base))
            return;
        XsdParticle? baseP = this.c.schema!.EffectiveParticle(@base);
        if (IsEmptyAsWritten(baseP) || IsEmptyAsWritten(ct.particle))
            return;
        bool baseAll = IsAllParticle(baseP);
        bool derAll = IsAllParticle(ct.particle);
        if (this.c.IsXsd10)
        {
            if (baseAll || derAll)
                throw XsdCompiler.Invalid("cos-all-limited.1.2", "an xs:all group may not be extended with further content");
            return;
        }
        if (baseAll && derAll)
        {
            if (baseP!.min != ct.particle!.min)
                throw XsdCompiler.Invalid("cos-all-limited", "an xs:all extending an xs:all must repeat its minOccurs");
        }
        else
            if (baseAll != derAll)
                throw XsdCompiler.Invalid("cos-all-limited.1.2", "an extension may not combine xs:all with another compositor");
    }

    /// <summary>go-xslt <code>wcNameSubsetOK</code>: the QName half of Wildcard Subset (1.1).</summary>
    internal static bool WcNameSubsetOK(XsdWildcard a, XsdWildcard b)
    {
        if (b.ExcludesDefined() && !a.ExcludesDefined())
            return false;
        // A name excluded by b (for a union: by one part and taken by no other)
        // must be excluded by a too
        List<XsdName> notNames = new();
        b.CollectNotNames(notNames);
        foreach (var name in notNames)
            if (a.Matches(name) && !b.Matches(name))
                return false;
        return true;
    }

    /// <summary>
    /// The case of the XSD 1.0 Attribute Wildcard Union (errata E1-10) that has no representation: a
    /// <code>##other</code> wildcard (not the target namespace and not absent) united with a list
    /// wildcard that admits absent but not that target namespace.
    /// </summary>
    private static bool Inexpressible(XsdWildcard other, XsdWildcard list)
    {
        if (!XsdWildcard.NsOther.Equals(other.nsMode) || !XsdWildcard.NsList.Equals(list.nsMode))
            return false;
        return list.namespaces.Contains("") && !list.namespaces.Contains(other.targetNS);
    }

    /// <summary>
    /// go-xslt <code>wcUnionExpressible10</code>: whether the union of two attribute wildcards has an
    /// XSD 1.0 representation (errata E1-10).
    /// </summary>
    private static bool WcUnionExpressible10(XsdWildcard a, XsdWildcard b)
    {
        if (a.parts.Count != 0 || b.parts.Count != 0)
            return true;
        return !Inexpressible(a, b) && !Inexpressible(b, a);
    }

    /// <summary>
    /// Whether one base particle already admits everything the derived open-content wildcard lets
    /// through: it must be a wildcard particle with <code>maxOccurs</code> unbounded whose namespace
    /// constraint includes the open-content wildcard's, whose excluded names (and
    /// <code>##defined</code>) the open-content wildcard does not admit, and whose processContents is
    /// no stricter than the open-content wildcard's.
    /// </summary>
    private static bool Covers(XsdParticle q, XsdOpenContent own, XsdVersion version)
    {
        return q.term is XsdWildcard w &&
            q.max == XsdConstants.Unbounded &&
            XsdRestrictionChecker.NsSubset(own.wildcard!, w, version) &&
            WcNameSubsetOK(own.wildcard!, w) &&
            XsdWildcard.ProcessRank(own.wildcard!.process) >= XsdWildcard.ProcessRank(w.process);
    }

    /// <summary>
    /// go-xslt <code>baseAdmitsOpenWildcard</code>: whether a base without open content already admits
    /// every child the derived type's open content lets through (deliberately narrow).
    /// </summary>
    private bool BaseAdmitsOpenWildcard(XsdComplexType @base, XsdOpenContent? own)
    {
        XsdParticle? p = this.c.schema!.EffectiveParticle(@base);
        if (p == null || own == null || own.wildcard == null)
            return false;
        List<XsdParticle> items = [p];
        if (p.term is XsdModelGroup mg && p.max == 1 && mg.compositor != XsdCompositor.All)
            items = mg.particles;
        if (items.Count == 0)
            return false;
        if (XsdOpenContent.ModeSuffix.Equals(own.mode))
            return Covers(items.LastOrNull()!, own, this.c.version);
        foreach (var q in items)
            if (!Covers(q, own, this.c.version))
                return false;
        return true;
    }

    /// <summary>
    /// go-xslt <code>checkOpenContentDerivation</code>: the {open content} halves of
    /// derivation-ok-restriction / cos-ct-extends (1.1).
    /// </summary>
    private void CheckOpenContentDerivation(XsdComplexType ct)
    {
        if (!(ct.baseType is XsdComplexType @base))
            return;
        XsdOpenContent? baseEff = this.c.schema!.EffectiveOpenContent(@base);
        XsdOpenContent? own = ct.openContent;
        if (own == null || XsdOpenContent.ModeNone.Equals(own.mode) || own.wildcard == null)
            return;
        if (XsdDerivation.Restriction.Equals(ct.derivation))
        {
            // Whatever the open content, a restriction whose children the base takes
            // all, with bindings it subsumes, is valid (Content Type Restricts)
            XsdSchema schema = this.c.schema;
            if (new XsdContentSubset(schema, new XsdRestrictionChecker(schema)).ContentSubset(ct.particle, schema.EffectiveOpenContent(ct), schema.EffectiveParticle(@base), baseEff) == XsdContentSubset.SubsetAnswer.Yes)
                return;
            // With an empty derived content model no open-content clause applies
            if (IsEmptyParticle(ct.particle))
                return;
            if (baseEff == null || baseEff.wildcard == null)
            {
                if (@base.IsAnyType || BaseAdmitsOpenWildcard(@base, own))
                    return;
                throw XsdCompiler.Invalid("derivation-ok-restriction", "a restriction cannot introduce open content over a closed base (" +
                    @base.name +
                                                                                                                                ")");
            }
            if (XsdOpenContent.ModeSuffix.Equals(baseEff.mode) && XsdOpenContent.ModeInterleave.Equals(own.mode))
                throw XsdCompiler.Invalid("derivation-ok-restriction", "open content mode cannot loosen suffix to interleave in a restriction of " +
                    @base.name);
            if (!XsdRestrictionChecker.NsSubset(own.wildcard, baseEff.wildcard, this.c.version) ||
                !WcNameSubsetOK(own.wildcard, baseEff.wildcard) ||
                XsdWildcard.ProcessRank(own.wildcard.process) < XsdWildcard.ProcessRank(baseEff.wildcard.process))
                throw XsdCompiler.Invalid("derivation-ok-restriction", "open-content wildcard is not a valid restriction of the base's (" +
                    @base.name +
                                                                                                                                ")");
        }
        else
            if (XsdDerivation.Extension.Equals(ct.derivation))
            {
                if (baseEff == null || baseEff.wildcard == null)
                    return;
                if (XsdOpenContent.ModeInterleave.Equals(baseEff.mode) &&
                    XsdOpenContent.ModeSuffix.Equals(own.mode))
                    throw XsdCompiler.Invalid("cos-ct-extends", "open content mode cannot narrow interleave to suffix in an extension of " +
                        @base.name);
            }
    }

    /// <summary>
    /// The work of .typeRestrictsFrom and .typeRestrictsFromStrict. Conservative: the
    /// answer is <code>false</code> only where the derivation is provably impossible, and
    /// <code>true</code> beyond a nesting depth of 32 and for anonymous types that can only be compared
    /// by identity. The cases by kind:
    /// <ul>
    /// <li>Both complex (or neither simple): <code>true</code> if either is anonymous or the base is
    /// xs:anyType; otherwise the {base type} chain of the derived type must reach the base (by identity
    /// or name) within .MAX_CHAIN steps. With <code>bRestrictionOnly</code> a step that is an
    /// extension ends the walk with <code>false</code>.</li>
    /// <li>Base simple, derived complex: <code>true</code> for an anonymous base; otherwise the complex
    /// chain is followed to its first simple type, which must restrict from the base (recursively); a
    /// complex type without a base gives <code>false</code>.</li>
    /// <li>Base complex, derived simple: only xs:anyType (or an anonymous base) gives
    /// <code>true</code>.</li>
    /// <li>Both simple: <code>true</code> if the base is on the derived type's restriction chain (by
    /// identity or by name), or is the plain built-in anySimpleType/anyAtomicType. A union base that is
    /// not itself a restriction accepts a type that restricts one of its members (an anonymous union
    /// without members accepts anything). Otherwise the varieties must agree; a list base, or a union
    /// base that is a restriction, is accepted only if anonymous; an atomic base is accepted if its
    /// primitive is xs:anyAtomicType, or if it is a plain built-in reference (no facets, not a declared
    /// type) from which the derived type's primitive derives in the built-in hierarchy.</li>
    /// </ul>
    /// </summary>
    private static bool TypeRestrictsFromDepth(IXsdType? derived, IXsdType? @base, int depth, bool restrictionOnly)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > 32)
            return true;

        XsdSimpleType? bs = @base as XsdSimpleType;
        XsdSimpleType? ds = derived as XsdSimpleType;
        if (bs == null && ds == null)
        {
            // Complex vs complex: the named derived chain must reach the named base
            if (!(@base is XsdComplexType bc) || !(derived is XsdComplexType dc))
                return true;
            if (bc.IsAnyType)
                return true;
            XsdComplexType cur = dc;
            for (int n = 0; n < MaxChain; n++)
            {
                if (cur == bc || (cur.name.Equals(bc.name) && !bc.name.IsZero))
                    return true;
                if (restrictionOnly && XsdDerivation.Extension.Equals(cur.derivation))
                    return false;
                if (!(cur.baseType is XsdComplexType next))
                    return false;
                cur = next;
            }
            return false;
        }
        if (bs != null && ds == null)
        {
            // Base simple, derived complex: the complex chain must reach a simple
            // type deriving from the base
            IXsdType? cur = derived;
            for (int n = 0; n < MaxChain; n++)
            {
                if (cur is XsdComplexType ct)
                {
                    if (ct.baseType == null)
                        return false;
                    // Type Derivation OK (Complex) clause 1: no extension step (1.0
                    // NameAndTypeOK 3.2.5, 1.1 section 3.4.6.4 clause 4.5), so an element
                    // of simple type may not take a complex type that extends it
                    if (restrictionOnly && XsdDerivation.Extension.Equals(ct.derivation))
                        return false;
                    cur = ct.baseType;
                }
                else
                    if (cur is XsdSimpleType st)
                        return TypeRestrictsFromDepth(st, bs, depth + 1, restrictionOnly);
                    else
                        return true;
            }
            return true;
        }
        if (bs == null)
        {
            // Base complex, derived simple: only anyType
            if (!(@base is XsdComplexType bc))
                return true;
            return bc.IsAnyType;
        }
        // Both simple: the base itself on the derived restriction chain
        XsdSimpleType? s = ds;
        for (int n = 0; s != null && n < MaxChain; n++)
        {
            if (s == bs || (!s.name.IsZero && s.name.Equals(bs.name)))
                return true;
            s = s.@base;
        }
        // anySimpleType/anyAtomicType admits any simple type
        if (bs.baseBuiltin &&
            bs.@base == null &&
            bs.name.IsZero &&
            bs.ResolvePrim() == AtomicType.AnyAtomicType)
            return true;
        if (bs.variety == XsdVariety.Union && bs.@base == null)
        {
            // Union member substitutability, only for a pristine union declaration
            foreach (var member in bs.members)
                if (TypeRestrictsFromDepth(ds, member, depth + 1, restrictionOnly))
                    return true;
            return bs.name.IsZero && bs.members.Count == 0;
        }
        if (ds!.variety != bs.variety)
            return false;
        // Same-variety list/union: derivation is only via the restriction chain
        if (bs.variety != XsdVariety.Atomic)
            return false;
        AtomicType bp = bs.ResolvePrim();
        if (bp == AtomicType.AnyAtomicType)
            return true;
        // A user-defined base is reached only through the chain; the built-in
        // hierarchy applies only to a plain built-in reference
        // (xs:dateTimeStamp is the one built-in with a facet of its own)
        if (!(bs.IsBuiltinReference && (!bs.facets.Any() || bs.prim == AtomicType.DateTimeStamp)))
            return false;
        return XsdDerivation.AtomDerivesFrom(ds.ResolvePrim(), bp);
    }

    /// <summary>
    /// The attribute-use checks of a complex type restriction against its complex base (XSD 1.1
    /// Structures section 3.4.6.3, Derivation Valid (Restriction, Complex)), for simple and complex
    /// content alike. Each attribute use of the restriction is matched by name against the base's
    /// effective attribute uses: a prohibited use may not remove a required base use
    /// (derivation-ok-restriction.3); a redeclared use's type must not provably fail to derive from the
    /// base use's type (.typeRestrictsFrom); in 1.1 {inheritable} must not change; a use without
    /// a base counterpart must be admitted by the base's attribute wildcard
    /// (derivation-ok-restriction.2.2). Uses whose type is not resolved are skipped. Finally the
    /// restriction's own attribute wildcard, if any, needs a base wildcard of which it is a namespace
    /// subset, not weaker in processContents and not admitting names the base excludes.
    /// </summary>
    private void CheckRestrictionAttributes(XsdComplexType ct, XsdComplexType @base)
    {
        XsdSchema? schema = this.c.schema;
        if (ct.attrUses.Count != 0)
        {
            XsdEffectiveAttributes baseAttrs = schema!.EffectiveAttrs(@base);
            Dictionary<XsdName, XsdAttributeUse> byName = new();
            foreach (var bu in baseAttrs.Uses)
                byName[bu.decl!.name] = bu;
            foreach (var use in ct.attrUses)
            {
                XsdAttributeUse? bu = byName.GetValueOrDefault(use.decl!.name);
                if (use.prohibited)
                {
                    // derivation-ok-restriction.3: a required base use may not be removed
                    if (bu != null && bu.required)
                        throw XsdCompiler.Invalid("derivation-ok-restriction.3", "required attribute " +
                            use.decl.name +
                            " cannot be prohibited in a restriction of " +
                            @base.name);
                    continue;
                }
                if (use.decl.type == null)
                    continue;
                // derivation-ok-restriction 2.1.2: a redeclared use's type must be
                // validly derived from the base use's (provable cases only)
                if (bu != null &&
                    bu.decl!.type != null &&
                    !TypeRestrictsFrom(use.decl.type, bu.decl.type))
                    throw XsdCompiler.Invalid("derivation-ok-restriction", "attribute " +
                        use.decl.name +
                        ": type is not derived from its type in base " +
                        @base.name);
                // 1.1: a restriction may not change {inheritable}
                if (bu != null && this.c.IsXsd11 && bu.inheritable != use.inheritable)
                    throw XsdCompiler.Invalid("derivation-ok-restriction", "attribute " +
                        use.decl.name +
                        ": {inheritable} must not change in a restriction");
                // derivation-ok-restriction 2.2: a use with no corresponding base use
                // must be admitted by the base's attribute wildcard
                if (bu == null)
                {
                    XsdWildcard? bw = baseAttrs.Wildcard;
                    if (bw == null || !bw.Matches(use.decl.name))
                        throw XsdCompiler.Invalid("derivation-ok-restriction.2.2", "attribute " +
                            use.decl.name +
                            " is not admitted by the base type's attribute wildcard");
                }
            }
        }
        // The restriction's own attribute wildcard may only narrow the base's
        XsdWildcard? rw = ct.attrWildcard;
        if (rw != null)
        {
            XsdWildcard? bw = schema!.EffectiveAttrs(@base).Wildcard;
            if (bw == null ||
                !XsdRestrictionChecker.NsSubset(rw, bw, this.c.version) ||
                XsdWildcard.ProcessRank(rw.process) < XsdWildcard.ProcessRank(bw.process) ||
                !WcNameSubsetOK(rw, bw))
                throw XsdCompiler.Invalid("", "attribute wildcard is not a valid restriction of base type " + @base.name);
        }
    }

    /// <summary>
    /// go-xslt <code>fillWildcardSiblings</code>: resolve <code>##definedSibling</code> for every
    /// wildcard of a content model (and of its open content): the excluded names are the element
    /// declarations of the model and their allowed substitutes.
    /// </summary>
    private void FillWildcardSiblings(XsdParticle? root, XsdOpenContent? oc)
    {
        XsdSchema? schema = this.c.schema;
        List<XsdWildcard> wCs = new();
        List<XsdName> names = new();
        if (oc != null && oc.wildcard != null && oc.wildcard.notSibling)
            wCs.Add(oc.wildcard);
        if (root != null)
        {
            HashSet<XsdModelGroup> seen = new();
            List<XsdParticle> stack = new();
            stack.Add(root);
            while (stack.Count != 0)
            {
                XsdParticle q = stack.RemoveLast();
                if (q.term is XsdElementDecl decl)
                {
                    names.Add(decl.name);
                    if (schema!.elements.Get(decl.name) == decl)
                    {
                        // A global reference admits its substitutes too
                        HashSet<XsdName> visited = new();
                        List<XsdName> heads = new();
                        heads.Add(decl.name);
                        while (heads.Count != 0)
                        {
                            XsdName head = heads.RemoveLast();
                            foreach (var member in schema.SubstMembersOf(head))
                                if (visited.Add(member.name))
                                {
                                    if (schema.SubstitutionAllowed(decl, member))
                                        names.Add(member.name);
                                    heads.Add(member.name);
                                }
                        }
                    }
                }
                else
                    if (q.term is XsdWildcard wc)
                    {
                        if (wc.notSibling)
                            wCs.Add(wc);
                    }
                    else
                        if (q.term is XsdModelGroup mg && seen.Add(mg))
                            PushReversed(stack, mg.particles);
            }
        }
        foreach (var wc in wCs)
        {
            wc.notNames.AddRange(names);
            // Filled once; a shared group keeps its first scope
            wc.notSibling = false;
        }
    }

    /// <summary>
    /// go-xslt <code>typeSignature</code>: a comparison key that treats two references to the same
    /// built-in or named type as equal; an anonymous type is its own key (identity).
    /// </summary>
    internal static object TypeSignature(IXsdType? type)
    {
        if (type is XsdSimpleType st)
        {
            if (st.baseBuiltin && st.name.IsZero && !st.facets.Any())
                return "b:" + (st.prim == null ? "" : st.prim.Value.LocalName);
            if (!st.name.IsZero)
                return "s:" + st.name;
            return st;
        }
        if (type is XsdComplexType ct)
        {
            if (!ct.name.IsZero)
                return "c:" + ct.name;
            return ct;
        }
        return "?";
    }

    /// <summary>
    /// go-xslt <code>checkElementConsistency</code>: two element particles with the same expanded name
    /// in one content model must have the same type.
    /// </summary>
    internal static void CheckElementConsistency(XsdParticle? root)
    {
        if (root == null)
            return;
        Dictionary<XsdName, object> sigs = new();
        HashSet<XsdModelGroup> seen = new();
        List<XsdParticle> stack = new();
        stack.Add(root);
        while (stack.Count != 0)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.term is XsdElementDecl decl)
            {
                object sig = TypeSignature(decl.type);
                object? prev = sigs.GetValueOrDefault(decl.name);
                if (prev != null && !prev.Equals(sig))
                    throw XsdCompiler.Invalid("", "inconsistent element declarations for " +
                        decl.name +
                        " in one content model");
                sigs[decl.name] = sig;
            }
            else
                if (p.term is XsdModelGroup mg && seen.Add(mg))
                    PushReversed(stack, mg.particles);
        }
    }

    /// <summary>
    /// go-xslt <code>checkAttrGroupCycles</code>: named attribute groups may not reference one another
    /// cyclically in XSD 1.0 (src-attribute_group.3). XSD 1.1 allows it (section 3.6.2.1): the groups
    /// of a cycle are completed by .closeAttrGroups with the graph returned here.
    /// </summary>
    internal static OrderedDictionary<XsdName, List<XsdName>>? CheckAttrGroupCycles(List<XsdSchemaDocument> docs, XsdVersion version)
    {
        OrderedDictionary<XsdName, List<XsdName>> graph = new();
        foreach (var sd in docs)
            foreach (var child in XsdNodes.Children(sd.element))
            {
                if (!XsdNodes.IsXS(child, "attributeGroup"))
                    continue;
                string? name = XsdNodes.Attr(child, "name");
                if (name == null)
                    continue;
                XsdName self = new XsdName(sd.tns, XsdWhiteSpace.CollapseText(name));
                foreach (var sub in XsdNodes.Children(child))
                    if (XsdNodes.IsXS(sub, "attributeGroup"))
                    {
                        string? @ref = XsdNodes.Attr(sub, "ref");
                        if (@ref != null)
                            graph.ComputeIfAbsent(self, k => new()).Add(XsdNodes.ResolveQName(sub, @ref));
                    }
            }
        // Iterative DFS with colours: 1 on the stack, 2 done
        Dictionary<XsdName, int> colour = new();
        foreach (var start in graph.KeySet())
        {
            if (colour.ContainsKey(start))
                continue;
            List<XsdName> path = new();
            List<int> next = new();
            colour[start] = (1);
            path.Add(start);
            next.Add((0));
            while (path.Count != 0)
            {
                int top = path.Count - 1;
                XsdName cur = path[top];
                List<XsdName>? edges = graph.Get(cur);
                int index = next[top];
                if (edges == null || index >= edges.Count)
                {
                    colour[cur] = (2);
                    path.RemoveLast();
                    next.RemoveLast();
                    continue;
                }
                next.Set(top, (index + 1));
                XsdName target = edges[index];
                int? state = colour.Get(target);
                if (state != null && state.Value == 1)
                {
                    if (version == XsdVersion.V10)
                        throw XsdCompiler.Invalid("", "circular attributeGroup reference");
                    return graph;
                }
                if (state == null)
                {
                    colour[target] = (1);
                    path.Add(target);
                    next.Add((0));
                }
            }
        }
        return null;
    }

    /// <summary>
    /// go-xslt <code>closeAttrGroups</code>: complete the attribute groups where some refer to each
    /// other in a circle, which XSD 1.1 allows (section 3.6.2.1: "all attribute groups in the cycle of
    /// references are included"). Each group gets the attribute uses and the intersected wildcards of
    /// every group it reaches by references, at any remove. The groups are read as built and all are
    /// replaced at the end, so the order does not matter. Iterative.
    /// </summary>
    internal static void CloseAttrGroups(IDictionary<XsdName, List<XsdName>> graph, IDictionary<XsdName, XsdAttributeGroup> attrGroups)
    {
        Dictionary<XsdName, XsdAttributeGroup> closed = new();
        foreach (var entry in attrGroups)
        {
            List<XsdAttributeUse> uses = new();
            Dictionary<XsdName, XsdAttributeUse> byName = new();
            XsdWildcard? wc = null;
            HashSet<XsdName> seen = new();
            List<XsdName> stack = [entry.Key];
            seen.Add(entry.Key);
            while (stack.Count != 0)
            {
                XsdName name = stack.RemoveLast();
                XsdAttributeGroup? ag = attrGroups.Get(name);
                if (ag == null)
                    continue;
                foreach (var use in ag.uses)
                {
                    XsdAttributeUse? prev = byName.PutIfAbsent(use.decl!.name, use);
                    if (prev == null)
                        uses.Add(use);
                    else
                        if (prev != use)
                            throw XsdCompiler.Invalid("ct-props-correct.4", "duplicate attribute " + use.decl.name);
                }
                wc = XsdComponentParser.IntersectWildcards(wc, ag.wildcard, true)!;
                List<XsdName>? refs = graph.Get(name);
                if (refs != null)
                    foreach (XsdName @ref in refs)
                        if (seen.Add(@ref))
                            stack.Add(@ref);
            }
            closed[entry.Key] = new XsdAttributeGroup(uses, wc);
        }
        foreach (var entry in closed)
            attrGroups.Get(entry.Key)!.AssignFrom(entry.Value);
    }

    /// <summary>
    /// go-xslt <code>checkAttrDerivation</code>: in a restriction an attribute carried over from the
    /// base keeps the base's fixed value, and a required base attribute may not become optional.
    /// </summary>
    internal void CheckAttrDerivation()
    {
        // Named and anonymous complex types
        foreach (var ct in this.c.allCTs)
        {
            if (!(ct.baseType is XsdComplexType @base) || ct.attrUses.Count == 0)
                continue;
            List<XsdAttributeUse> baseUses = this.c.schema!.EffectiveAttrs(@base).Uses;
            if (XsdDerivation.Extension.Equals(ct.derivation))
            {
                // ct-props-correct.4: an extension has the attribute uses of its base
                // as well as its own (3.4.2), and no two of them the same name. One
                // use that both have from one attribute group is one.
                foreach (var bu in baseUses)
                    foreach (var du in ct.attrUses)
                        if (du != bu &&
                            !du.prohibited &&
                            !bu.prohibited &&
                            du.decl != bu.decl &&
                            du.decl!.name.Equals(bu.decl!.name))
                            throw XsdCompiler.Invalid("ct-props-correct.4", "attribute " + du.decl.name + " is declared by the base type already");
                continue;
            }
            if (!XsdDerivation.Restriction.Equals(ct.derivation))
                continue;
            Dictionary<XsdName, XsdAttributeUse> byName = new();
            foreach (var use in baseUses)
                byName[use.decl!.name] = use;
            foreach (var du in ct.attrUses)
            {
                XsdAttributeUse? bu = byName.GetValueOrDefault(du.decl!.name);
                if (bu == null)
                    continue;
                if (bu.hasFixed &&
                    (!du.hasFixed ||
                    !XsdSimpleTypeValidator.SameFixed(bu.decl!.type, du.@fixed, du.valueConstraintScope, bu.@fixed, bu.valueConstraintScope, this.c.version)))
                    throw XsdCompiler.Invalid("", "attribute " + du.decl.name.Local + " must keep the base fixed value");
                if (bu.required && !du.required)
                    throw XsdCompiler.Invalid("", "required attribute " +
                        du.decl.name.Local +
                        " cannot be relaxed by restriction");
            }
        }
    }

    /// <summary>
    /// go-xslt <code>checkFinalDerivation</code>: a complex type may not derive from a base whose
    /// {final} forbids that method.
    /// </summary>
    internal void CheckFinalDerivation()
    {
        // Named and anonymous complex types
        foreach (var ct in this.c.allCTs)
        {
            if (ct.derivation.Length == 0)
                continue;
            if (ct.baseType is XsdComplexType @base && @base.final.Contains(ct.derivation))
                throw XsdCompiler.Invalid("", "derivation by " + ct.derivation + " from a final base type is not allowed");
        }
    }

    /// <summary>
    /// go-xslt <code>isEmptyParticle</code>: whether a content model is empty in the sense of having
    /// no particles at all - <code>null</code>, or a model group without members. Occurrence counts
    /// are not considered, so an optional non-empty group is not empty.
    /// </summary>
    internal static bool IsEmptyParticle(XsdParticle? particle)
    {
        if (particle == null)
            return true;
        if (particle.term is XsdModelGroup mg)
            return mg.particles.Count == 0;
        return false;
    }

    /// <summary>
    /// go-xslt <code>emptyAsWritten</code>: whether a particle makes an empty
    /// {content type} by the XML mapping rules of complex content (XSD 1.0 and
    /// 1.1 3.4.2): none at all, maxOccurs="0", or a model group without
    /// children written in place (no group reference) that is no xs:choice with
    /// minOccurs other than 0 (such a choice can match nothing at all).
    /// </summary>
    internal static bool IsEmptyAsWritten(XsdParticle? particle)
    {
        if (particle == null || particle.max == 0)
            return true;
        return particle.term is XsdModelGroup mg &&
            !particle.groupRef &&
            mg.particles.Count == 0 &&
            (mg.compositor != XsdCompositor.Choice || particle.min == 0);
    }

    /// <summary>
    /// go-xslt <code>emptyContentType</code>: whether the {content type} of a
    /// complex type is empty by the XML mapping rules of complex content (XSD 1.0
    /// and 1.1 3.4.2), which is a question of how the model is written, not of
    /// what it matches: no model group, an xs:all or xs:sequence without
    /// children, an xs:choice without children and minOccurs="0", or (spelled out
    /// in 1.1; in 1.0 the group then "corresponds to no component at all")
    /// maxOccurs="0". A reference to a group that is empty is element-only
    /// content. An extension that adds nothing has the content type of its base.
    /// Iterative over the base types; a circular derivation gives no answer, so
    /// <code>false</code>.
    /// </summary>
    internal static bool IsEmptyContentType(XsdComplexType type)
    {
        HashSet<XsdComplexType> seen = new();
        XsdComplexType cur = type;
        while (seen.Add(cur))
        {
            if (cur.kind != XsdContentKind.Empty && cur.kind != XsdContentKind.ElementOnly)
                return false;
            if (!IsEmptyAsWritten(cur.particle))
                return false;
            if (!XsdDerivation.Extension.Equals(cur.derivation))
                return true;
            if (!(cur.baseType is XsdComplexType @base))
                return true;
            cur = @base;
        }
        return false;
    }

    /// <summary>go-xslt <code>isAllParticle</code>.</summary>
    internal static bool IsAllParticle(XsdParticle? particle)
    {
        return particle != null &&
            particle.term is XsdModelGroup mg &&
            mg.compositor == XsdCompositor.All;
    }

    /// <summary>
    /// go-xslt <code>particleEmptiable</code>: whether a particle can match the empty sequence
    /// (depth-bounded, optimistic beyond the bound).
    /// </summary>
    internal static bool ParticleEmptiable(XsdParticle? particle, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle == null || depth > 32)
            return true;
        if (particle.min == 0)
            return true;
        if (!(particle.term is XsdModelGroup mg))
            return false;
        if (mg.particles.Count == 0)
            return true;
        if (mg.compositor == XsdCompositor.Choice)
        {
            foreach (var sub in mg.particles)
                if (ParticleEmptiable(sub, depth + 1))
                    return true;
            return false;
        }
        foreach (var sub in mg.particles)
            if (!ParticleEmptiable(sub, depth + 1))
                return false;
        return true;
    }

    /// <summary>go-xslt <code>xsdPrimitiveOf</code>: the XSD primitive at the root of a built-in type's branch.</summary>
    internal static AtomicType XsdPrimitiveOf(AtomicType type)
    {
        if (type.IsIntegerFamily)
            return AtomicType.Decimal;
        return (type) switch
        {
            AtomicType.NormalizedString or AtomicType.Token or AtomicType.Language or AtomicType.Name or AtomicType.NCName or AtomicType.Id or AtomicType.IdRef or AtomicType.Entity or AtomicType.NmToken => AtomicType.String,
                AtomicType.DateTimeStamp => AtomicType.DateTime,
                _ => type,
        };
    }

    /// <summary>
    /// go-xslt <code>typeRestrictsFrom</code>: whether derived is a valid restriction of base.
    /// Conservative: true unless provably not.
    /// </summary>
    internal static bool TypeRestrictsFrom(IXsdType? derived, IXsdType? @base)
    {
        return TypeRestrictsFromDepth(derived, @base, 0, false);
    }

    /// <summary>
    /// go-xslt <code>typeRestrictsFromStrict</code>: .typeRestrictsFrom where an extension
    /// step anywhere in the complex chain disqualifies (rcase-NameAndTypeOK).
    /// </summary>
    internal static bool TypeRestrictsFromStrict(IXsdType? derived, IXsdType? @base)
    {
        return TypeRestrictsFromDepth(derived, @base, 0, true);
    }

    /// <summary>
    /// The XSD 1.1 half of go-xslt <code>contentRestricts</code>: compare what the
    /// content models of a restriction and of its base match (Content Type
    /// Restricts, section 3.4.6.4, XsdContentSubset). Not for XSD 1.0 or
    /// a base xs:anyType.
    /// </summary>
    private bool ContentRestrictsBySubset(XsdComplexType ct, XsdComplexType @base, XsdParticle? baseP, XsdRestrictionChecker rc)
    {
        if (!this.c.IsXsd11 || @base.IsAnyType)
            return false;
        XsdSchema? schema = this.c.schema;
        XsdContentSubset subset = new XsdContentSubset(schema!, rc);
        switch (subset.ContentSubset(ct.particle, schema!.EffectiveOpenContent(ct), baseP, schema.EffectiveOpenContent(@base)))
        {
            case XsdContentSubset.SubsetAnswer.No:
                throw XsdCompiler.Invalid("", "content model is not a valid restriction of base type " +
                    @base.name +
                                                                              subset.Refusal);
            case XsdContentSubset.SubsetAnswer.Yes:
                // As go-xslt: the suite has particlesK006 (a sequence that restricts an
                // optional xs:all by making its required member optional) invalid in
                // 1.1 too, so that case is left to the particle comparison
                return baseP == null ||
                    baseP.min > 0 ||
                    baseP.max == 0 ||
                    !IsAllParticle(baseP) ||
                    IsAllParticle(ct.particle);
            default:
                return false;
        }
    }

    /// <summary>
    /// go-xslt <code>checkAllRestrictions</code>: the per-type derivation checks over every complex
    /// type, named and anonymous.
    /// 
    /// For each type in turn: the all-group checks (extension and placement), the base-kind checks of
    /// src-ct, and in 1.1 the open-content derivation; cos-element-consistent on the effective content
    /// model of an extension, plus the 1.1 additions over every effective model; in 1.0 the
    /// expressibility of the attribute wildcard union of an extension and its base. A restriction of a
    /// complex type must then be a valid particle restriction of the base's effective content model
    /// (XsdRestrictionChecker.particleRestrictsOK) and pass the attribute checks.
    /// 
    /// </summary>
    internal void CheckAllRestrictions()
    {
        XsdSchema? schema = this.c.schema;
        foreach (var ct in this.c.allCTs)
        {
            CheckAllLimited(ct);
            CheckAllPlacement(ct);
            CheckContentBaseKind(ct);
            // Open-content derivation validity (1.1)
            if (this.c.IsXsd11)
                CheckOpenContentDerivation(ct);
            // EDC must also hold on the post-extension content model
            if (XsdDerivation.Extension.Equals(ct.derivation))
                CheckElementConsistency(schema!.EffectiveParticle(ct));
            // 1.1 EDC additions over the effective model
            if (this.c.IsXsd11)
                CheckElementConsistency11(schema!.EffectiveParticle(ct));
            // XSD 1.0 Attribute Wildcard Union expressibility (errata E1-10)
            if (this.c.IsXsd10 &&
                XsdDerivation.Extension.Equals(ct.derivation) &&
                ct.attrWildcard != null &&
                ct.baseType is XsdComplexType extBase)
            {
                XsdWildcard? bw = schema!.EffectiveAttrs(extBase).Wildcard;
                if (bw != null && !WcUnionExpressible10(ct.attrWildcard, bw))
                    throw XsdCompiler.Invalid("src-ct", "the attribute wildcard union of " +
                        ct.name +
                        " and its base is not expressible in XSD 1.0");
            }
            if (!XsdDerivation.Restriction.Equals(ct.derivation))
                continue;
            if (!(ct.baseType is XsdComplexType @base))
                continue;
            XsdParticle? baseP = schema!.EffectiveParticle(@base);
            XsdRestrictionChecker rc = new XsdRestrictionChecker(schema);
            if (!ContentRestrictsBySubset(ct, @base, baseP, rc))
            {
                // An empty {content type} restricts one that is empty or can be
                // (derivation-ok-restriction 5.3), however the emptiness is written
                bool emptyOK = IsEmptyAsWritten(ct.particle) && (baseP == null || ParticleEmptiable(baseP, 0));
                if (!emptyOK && !rc.ParticleRestrictsOK(ct.particle, baseP))
                    throw XsdCompiler.Invalid("", "content model is not a valid restriction of base type " + @base.name);
            }
            CheckRestrictionAttributes(ct, @base);
        }
    }

    /// <summary>
    /// go-xslt <code>checkGroupCycles</code>: a model group may not contain itself, directly or
    /// transitively.
    /// </summary>
    internal void CheckGroupCycles()
    {
        HashSet<XsdModelGroup> done = new();
        foreach (var start in this.c.groups.Values)
        {
            if (done.Contains(start))
                continue;
            // Iterative DFS: the groups on the current path
            HashSet<XsdModelGroup> inPath = new();
            List<XsdModelGroup> path = new();
            List<int> next = new();
            inPath.Add(start);
            path.Add(start);
            next.Add((0));
            while (path.Count != 0)
            {
                int top = path.Count - 1;
                XsdModelGroup cur = path[top];
                int index = next[top];
                if (index >= cur.particles.Count)
                {
                    inPath.Remove(cur);
                    done.Add(cur);
                    path.RemoveLast();
                    next.RemoveLast();
                    continue;
                }
                next.Set(top, (index + 1));
                if (!(cur.particles[index].term is XsdModelGroup sub))
                    continue;
                if (inPath.Contains(sub))
                    throw XsdCompiler.Invalid("", "circular group reference");
                if (done.Contains(sub))
                    continue;
                inPath.Add(sub);
                path.Add(sub);
                next.Add((0));
            }
        }
    }

    /// <summary>
    /// go-xslt <code>fillAllWildcardSiblings</code>: ._fillWildcardSiblings over every complex
    /// type, once substitution groups are known.
    /// </summary>
    internal void FillAllWildcardSiblings()
    {
        foreach (var ct in this.c.allCTs)
            FillWildcardSiblings(ct.particle, ct.openContent);
    }

    /// <summary>
    /// go-xslt <code>checkSubstitutionGroups</code>: a member's type must be validly derived from the
    /// head's (e-props-correct.4), and the head's {final} bars a member reaching the head's type by an
    /// excluded method.
    /// </summary>
    internal void CheckSubstitutionGroups()
    {
        XsdSchema? schema = this.c.schema;
        foreach (var entry in schema!.substMembers)
        {
            XsdName headName = entry.Key;
            XsdElementDecl? head = schema.elements.Get(headName);
            if (head == null || head.type == null)
                continue;
            foreach (var member in entry.Value)
            {
                if (member.type == null || XsdDerivation.TypeIdentityEqual(member.type, head.type))
                    continue;
                if (member.type == XsdSimpleType.Absent || head.type == XsdSimpleType.Absent)
                    continue;
                // e-props-correct.4
                if (!XsdDerivation.DerivesFrom(member.type, head.type))
                    throw XsdCompiler.Invalid("e-props-correct.4", "element " +
                        member.name +
                        ": type is not derived from the type of substitution-group head " +
                        headName);
                foreach (var method in XsdDerivation.DerivationMethodsTo(member.type, head.type))
                    if (head.final.Contains(method))
                        throw XsdCompiler.Invalid("cos-equiv-derived-ok-rec", "element " +
                            member.name +
                            " may not join the substitution group of " +
                            headName +
                            ": " +
                            method +
                            " is final there");
            }
        }
    }
}
