// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

// Record field reads raise badrecord. Pattern-headed functions instead fail
// their clause and include the arguments. OTP inlines several accessors.
internal static class CerlAccess
{
    internal static Term Get(CerlCall call) => call.Name switch
    {
        AliasVar => call.Read(AliasKind, 0, 3060),
        AliasPat => call.Read(AliasKind, 1, 3071),
        ApplyOp => call.Read(ApplyKind, 0, 3235),
        ApplyArgs => call.Read(ApplyKind, 1, 3246),
        BinarySegments => call.Read(BinaryKind, 0, 2213),
        BitstrVal => call.Read(BitstrKind, 0, 2318),
        BitstrSize => call.Read(BitstrKind, 1, 2329),
        BitstrUnit => call.Read(BitstrKind, 2, 2373),
        BitstrType => call.Read(BitstrKind, 3, 2384),
        BitstrFlags => call.Read(BitstrKind, 4, 2395),
        CallModule => call.Read(CallKind, 0, 3323),
        CallName => call.Read(CallKind, 1, 3334),
        CallArgs => call.Read(CallKind, 2, 3345),
        CaseArg => call.Read(CaseKind, 0, 2785),
        CaseClauses => call.Read(CaseKind, 1, 2796),
        CatchBody => call.Read(CatchKind, 0, 3611),
        ClausePats => call.Read(ClauseKind, 0, 2892),
        ClauseGuard => call.Read(ClauseKind, 1, 2903),
        ClauseBody => call.Read(ClauseKind, 2, 2914),
        FunVars => call.Read(FunKind, 0, 2452),
        FunBody => call.Read(FunKind, 1, 2463),
        LetVars => call.Read(LetKind, 0, 2602),
        LetArg => call.Read(LetKind, 1, 2613),
        LetBody => call.Read(LetKind, 2, 2624),
        LetrecDefs => call.Read(LetrecKind, 0, 2702),
        LetrecBody => call.Read(LetrecKind, 1, 2713),
        MapPairOp => call.Match(MapPairKind, 0, 1646),
        MapPairKey => call.Match(MapPairKind, 1, 1625),
        MapPairVal => call.Match(MapPairKind, 2, 1636),
        RecordArg => call.Match(RecordKind, 0, 1706),
        RecordId => call.Match(RecordKind, 1, 1694),
        RecordEs => call.Match(RecordKind, 2, 1683),
        RecordPairKey => call.Match(RecordPairKind, 0, 1768),
        RecordPairVal => call.Match(RecordPairKind, 1, 1779),
        ModuleName => call.Read(ModuleKind, 0, 630),
        ModuleExports => call.Read(ModuleKind, 1, 641),
        ModuleAttrs => call.Read(ModuleKind, 2, 653),
        ModuleDefs => call.Read(ModuleKind, 3, 664),
        PrimopName => call.Read(PrimopKind, 0, 3417),
        PrimopArgs => call.Read(PrimopKind, 1, 3428),
        ReceiveClauses => call.Read(ReceiveKind, 0, 3156),
        ReceiveTimeout => call.Read(ReceiveKind, 1, 3167),
        ReceiveAction => call.Read(ReceiveKind, 2, 3178),
        SeqArg => call.Read(SeqKind, 0, 2533),
        SeqBody => call.Read(SeqKind, 1, 2544),
        TryArg => call.Read(TryKind, 0, 3510),
        TryVars => call.Read(TryKind, 1, 3521),
        TryBody => call.Read(TryKind, 2, 3532),
        TryEvars => call.Read(TryKind, 3, 3543),
        TryHandler => call.Read(TryKind, 4, 3554),
        ValuesEs => call.Read(ValuesKind, 0, 2137),
        VarName => call.Read(VarKind, 0, 2060),
        IntVal => call.Read(LiteralKind, 0, 721),
        FloatVal => call.Read(LiteralKind, 0, 779),
        AtomVal => call.Read(LiteralKind, 0, 844),
        CharVal => call.Read(LiteralKind, 0, 947),
        StringVal => call.Read(LiteralKind, 0, 1033),
        Concrete => call.Match(LiteralKind, 0, 437),
        FnameId => FunctionName(call, 0, 2070),
        FnameArity => FunctionName(call, 1, 2081),
        ValuesArity => call.Length(call.Read(ValuesKind, 0, 2137), 2151),
        FunArity => call.Length(call.Read(FunKind, 0, 2452), 2477),
        LetArity => call.Length(call.Read(LetKind, 0, 2602), 2638),
        ClauseArity => call.Length(call.Read(ClauseKind, 0, 2892), 2928),
        CaseArity => CaseCount(call),
        ApplyArity => call.Length(call.Read(ApplyKind, 1, 3246), 3260),
        CallArity => call.Length(call.Read(CallKind, 2, 3345), 3359),
        PrimopArity => call.Length(call.Read(PrimopKind, 1, 3428), 3442),
        ModuleVars => Names(
            call,
            call.Read(ModuleKind, 3, 664),
            ModuleVarsComprehension,
            676
        ),
        LetrecVars => Names(
            call,
            call.Read(LetrecKind, 0, 2702),
            LetrecVarsComprehension,
            2728
        ),
        _ => throw new ArgumentOutOfRangeException(nameof(call))
    };

    private static Term CaseCount(CerlCall call)
    {
        Term clauses = call.Read(CaseKind, 1, 2796);
        if (clauses is not Cons cell)
            throw call.BadArgument(2808, ErlangModuleNames.Head, clauses);
        if (Kind(cell.Head) != ClauseKind)
            throw call.InvalidRecord(2892, cell.Head);

        return call.Length(Field(cell.Head), 2928);
    }

    private static Term FunctionName(CerlCall call, int index, int line)
        => Kind(call[0]) == VarKind && Field(call[0]) is TupleTerm { Items.Count: 2 } pair
            ? pair.Items[index] : throw call.Clause(line);

    private static Term Names(
        CerlCall call,
        Term defs,
        string comprehension,
        int line
    )
    {
        List<Term> names = [];
        while (defs is Cons cell && cell.Head is TupleTerm { Items.Count: 2 } pair)
        {
            names.Add(pair.Items[0]);
            defs = cell.Tail;
        }
        if (defs is Nil)
            return Cons.From(names);

        var frame = CerlCall.Frame(comprehension, 1, line);
        using var continuation = names.Count == 0 ? null : frame.Enter(call.Context);
        Term reason = defs is Cons item
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), item.Head)
            : Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), defs);

        throw frame.Error(call.Context, reason);
    }

    internal static ValueTask<Term> BitSize(CerlCall call)
    {
        Term node = call[0];
        if (Kind(node) != BitstrKind)
            throw call.Mismatch(2346, node);

        Term? size = Value(Field(node, 1));
        if (size is not null)
        {
            Term type = Constant(call, Field(node, 3));
            if (size is Atom { Name: AllBits } && type is Atom { Name: BinaryBits })
                return ValueTask.FromResult<Term>(Term.A(AllBits));
            if (size is Atom { Name: DefaultSize } && type is Atom { Name: Utf8Bits or Utf16Bits or Utf32Bits })
                return ValueTask.FromResult<Term>(Term.A(UtfBits));
            if (size is Integer number && number.Value >= 0)
                return call.Primitive(
                    2355,
                    ErlangOperators.Multiply,
                    size,
                    Constant(call, Field(node, 2))
                );
        }

        return ValueTask.FromResult<Term>(Term.A(AnyBits));
    }

    private static Term Constant(CerlCall call, Term node)
        => Value(node) ?? throw CerlCall.Frame(InlinedConcrete, 1, 437).Clause(call.Context, [node]);
}
