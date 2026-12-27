// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlPredicates
{
    internal static Term Test(CerlCall call)
    {
        Term node = call[0];
        string? kind = Kind(node);
        Term? value = kind == LiteralKind ? Field(node) : null;
        if (call.Name == IsCMapPattern)
            return call.Match(MapKind, 2, 1488);

        bool result = call.Name switch
        {
            IsCAlias => kind == AliasKind,
            IsCApply => kind == ApplyKind,
            IsCBinary => kind == BinaryKind,
            IsCBitstr => kind == BitstrKind,
            IsCCall => kind == CallKind,
            IsCCase => kind == CaseKind,
            IsCCatch => kind == CatchKind,
            IsCClause => kind == ClauseKind,
            IsCFun => kind == FunKind,
            IsCLet => kind == LetKind,
            IsCLetrec => kind == LetrecKind,
            IsCModule => kind == ModuleKind,
            IsCPrimop => kind == PrimopKind,
            IsCReceive => kind == ReceiveKind,
            IsCRecord => kind == RecordKind,
            IsCSeq => kind == SeqKind,
            IsCTry => kind == TryKind,
            IsCValues => kind == ValuesKind,
            IsCVar => kind == VarKind,
            IsLeaf => call.CheckedType(303) is VarKind or LiteralKind,
            IsLiteral => kind == LiteralKind,
            IsLiteralTerm => LiteralTerm(node),
            IsData => kind is LiteralKind or TupleKind or ConsKind,
            IsCFname => kind == VarKind && Field(node) is TupleTerm { Items.Count: 2 } pair
                && pair.Items[0] is Atom && pair.Items[1] is Integer arity && arity.Value >= 0,
            IsCInt => value is Integer,
            IsCFloat => value is FloatTerm,
            IsCAtom => value is Atom,
            IsCChar => Character(value, false),
            IsPrintChar => Character(value, true),
            IsCString => CharList(value, false),
            IsPrintString => CharList(value, true),
            IsCNil => value is Nil,
            IsCList => IsList(node),
            IsCCons => kind == ConsKind || value is Cons,
            IsCTuple => kind == TupleKind || value is TupleTerm,
            IsCMap => kind == MapKind || value is MapTerm,
            IsCMapEmpty => kind == MapKind && Field(node, 1) is Nil || value is MapTerm { Entries.Count: 0 },
            _ => throw new ArgumentOutOfRangeException(nameof(call))
        };

        return CoreModules.Boolean(result);
    }

    private const int LastLatin1 = 255;

    private static bool Character(Term? term, bool printable)
    {
        if (term is not Integer number || number.Value < 0 || number.Value > LastLatin1)
            return false;

        return !printable || (int)number.Value is >= 32 and <= 126 or >= 160 or 8 or 9 or 10 or 11 or 12 or 13 or 27 or 127;
    }

    private static bool CharList(Term? value, bool printable)
    {
        while (value is Cons cell)
        {
            if (!Character(cell.Head, printable))
                return false;
            value = cell.Tail;
        }

        return value is Nil;
    }

    private static bool IsList(Term node)
    {
        while (Kind(node) == ConsKind)
            node = Field(node, 1);
        Term? value = Value(node);
        while (value is Cons cell)
            value = cell.Tail;

        return value is Nil;
    }

    // The improper tail is itself a candidate literal. Local funs are not.
    private static bool LiteralTerm(Term root)
    {
        var pending = new Stack<Term>();
        pending.Push(root);
        while (pending.TryPop(out Term? term))
        {
            switch (term)
            {
                case Integer or FloatTerm or Atom or Nil or BitString or FunctionTerm { ExternalIdentity: not null }:
                    continue;
                case Cons cell:
                    pending.Push(cell.Tail);
                    pending.Push(cell.Head);
                    break;
                case TupleTerm tuple:
                    foreach (Term member in tuple.Items)
                        pending.Push(member);
                    break;
                case MapTerm map:
                    foreach (var entry in map.Entries)
                    {
                        pending.Push(entry.Key);
                        pending.Push(entry.Value);
                    }
                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}
