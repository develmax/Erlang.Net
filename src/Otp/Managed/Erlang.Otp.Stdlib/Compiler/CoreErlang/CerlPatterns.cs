// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal static class CerlPatterns
{
    private readonly record struct Pending(Term Source, CerlPath? Path, bool Sequence);

    internal static Term Variables(CerlCall call)
    {
        Term root = call.Name == ClauseVars ? call.Read(ClauseKind, 0, 2892) : call[0];
        Term result = Nil.Value;
        var pending = new Stack<Pending>();
        pending.Push(new Pending(root, null, call.Name != PatVars));
        while (pending.TryPop(out var current))
        {
            if (current.Sequence)
            {
                switch (current.Source)
                {
                    case Cons cell:
                        pending.Push(new Pending(cell.Tail, current.Path, true));
                        pending.Push(new Pending(cell.Head, CerlPath.Push(
                            current.Path,
                            PatListVars,
                            2,
                            3002
                        ), false));
                        break;
                    case Nil:
                        break;
                    default:
                        using (CerlPath.Enter(call.Context, current.Path))
                            throw CerlCall.Frame(PatListVars, 2, 3001).Clause(call.Context, [current.Source, result]);
                }
                continue;
            }

            Term node = current.Source;
            string? kind = Kind(node);
            switch (kind)
            {
                case VarKind:
                    result = new Cons(node, result);
                    break;
                case LiteralKind:
                    break;
                case ConsKind:
                    pending.Push(new Pending(Field(node), current.Path, false));
                    pending.Push(new Pending(Field(node, 1), CerlPath.Push(
                        current.Path,
                        PatVars,
                        2,
                        2965
                    ), false));
                    break;
                case TupleKind or BinaryKind:
                    pending.Push(new Pending(Field(node), current.Path, true));
                    break;
                case MapKind:
                    pending.Push(new Pending(Field(node, 1), current.Path, true));
                    break;
                case MapPairKind:
                    // A key can only refer to existing variables.
                    pending.Push(new Pending(Term.List(Field(node), Field(node, 2)), current.Path, true));
                    break;
                case BitstrKind:
                    pending.Push(new Pending(Field(node), current.Path, false));
                    break;
                case AliasKind:
                    result = new Cons(Field(node), result);
                    pending.Push(new Pending(Field(node, 1), current.Path, false));
                    break;
                case RecordKind:
                    pending.Push(new Pending(Field(node, 2), current.Path, true));
                    break;
                case RecordPairKind:
                    pending.Push(new Pending(Term.List(Field(node, 1)), current.Path, true));
                    break;
                case null:
                    using (CerlPath.Enter(call.Context, CerlPath.Push(
                        current.Path,
                        PatVars,
                        2,
                        2959
                    )))
                        RequireKind(call.Context, node);
                    break;
                default:
                    using (CerlPath.Enter(call.Context, current.Path))
                        throw CerlCall.Frame(PatVars, 2, 2959).Case(call.Context, Term.A(kind));
            }
        }

        return result;
    }
}
