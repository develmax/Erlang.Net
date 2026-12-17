using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Backward meet over argument positions, including mutually recursive
        // forwarding edges. Only concrete constructors introduce a type fact.
        private bool HasClosedCursorPair(FunctionDefinition target, int column, Atom empty)
        {
            var calls = new Dictionary<(string, int), List<(FunctionDefinition Caller, Clause Row, Expr.Call Call)>>();
            var open = new HashSet<(string, int)>(owner.exportedFunctions);
            foreach (var caller in localFunctions.Values)
            {
                foreach (var row in caller.Clauses)
                {
                    foreach (var site in LocalFunctionEntries.ClauseExpressions([row]).SelectMany(LocalFunctionEntries.Walk))
                    {
                        if (site is Expr.FunctionReference reference)
                        {
                            open.Add((reference.Name, reference.Arity));
                        }
                        else if (site is Expr.Call { Module: null, DynamicRemote: false } call)
                        {
                            var key = (call.Function, call.Arguments.Count);
                            if (!calls.TryGetValue(key, out var incoming))
                            {
                                calls[key] = incoming = [];
                            }

                            incoming.Add((caller, row, call));
                        }
                    }
                }
            }

            var pending = new Queue<(string Name, int Arity, int Position)>();
            var seen = new HashSet<(string, int, int)>();
            pending.Enqueue((target.Name, target.Arity, column));
            bool concrete = false;
            while (pending.TryDequeue(out var point))
            {
                if (!seen.Add(point))
                {
                    continue;
                }

                var key = (point.Name, point.Arity);
                if (open.Contains(key) || owner.IsDeclaredNative(key) || !calls.TryGetValue(key, out var incoming))
                {
                    return false;
                }

                foreach (var (caller, row, call) in incoming)
                {
                    var value = call.Arguments[point.Position];
                    if (value is Expr.Tuple { Items: [Expr.Tuple { Items.Count: 2 }, _] }
                        or Expr.Tuple { Items: [Expr.Literal { Value: TupleTerm { Items.Count: 2 } }, _] }
                        or Expr.Literal { Value: TupleTerm { Items: [TupleTerm { Items.Count: 2 }, _] } }
                        || value is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] } && empty.Equals(tag)
                        || value is Expr.Literal { Value: TupleTerm { Items: [Atom kind, _] } } && empty.Equals(kind))
                    {
                        concrete = true;
                        continue;
                    }

                    if (value is not Expr.Variable source || !HasUnshadowedInvocation(row, call))
                    {
                        return false;
                    }

                    int position = -1;
                    for (int i = 0; i < row.Patterns.Count; i++)
                    {
                        if (row.Patterns[i] is Erlang.Pattern.Variable variable && variable.Name == source.Name
                            || row.Patterns[i] is AliasPattern alias && TryReadPatternAlias(alias, out var name, out _)
                                && name.Name == source.Name)
                        {
                            position = i;
                            break;
                        }
                    }

                    if (position < 0)
                    {
                        return false;
                    }

                    pending.Enqueue((caller.Name, caller.Arity, position));
                }
            }

            return concrete;
        }

        private sealed record StackCursorRow(
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable First,
            Erlang.Pattern.Variable Second,
            Erlang.Pattern.Variable? PushFirst,
            Erlang.Pattern.Variable? PushSecond,
            Erlang.Pattern Items,
            Erlang.Pattern Cursor,
            Expr Body
        )
        {
            public bool Push => PushFirst is not null;

            public bool Accepts(params Erlang.Pattern[] other) =>
                Push ? IndependentVariables(
                    other,
                    State,
                    First,
                    Second,
                    PushFirst!,
                    PushSecond!
                )
                    : IndependentVariables(
                        other,
                        State,
                        First,
                        Second
                    );

            public bool Forwards(Expr state, Expr left, Expr right) =>
                state is Expr.Variable input && input.Name == State.Name
                && (Push ? RebuildsListCell(left, PushFirst!, First) && RebuildsListCell(right, PushSecond!, Second)
                    : MatchesVariables([left, right], First, Second));

            public static StackCursorRow? Read(Clause row) => row.Patterns switch
            {
                [var items, var cursor, Erlang.Pattern.Variable state, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    => new(
                        state,
                        first,
                        second,
                        null,
                        null,
                        items,
                        cursor,
                        row.Body
                    ),
                [Erlang.Pattern.Variable head, Erlang.Pattern.Variable state, Erlang.Pattern.Variable first,
                    Erlang.Pattern.Variable second, Erlang.Pattern.Variable value, var items, var cursor]
                    => new(
                        state,
                        first,
                        second,
                        head,
                        value,
                        items,
                        cursor,
                        row.Body
                    ),
                _ => null
            };
        }

        private bool TryEmitPairedStackCursor(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity is not (5 or 7)
                || function.Clauses is not [{ Guard: null } a, { Guard: null } b, { Guard: null } c, { Guard: null } d]
                || StackCursorRow.Read(a) is not
                {
                    Items: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                    Cursor: Erlang.Pattern.Variable cursor,
                    Body: Expr.Call
                    {
                        Arguments: [var state, Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable source]
                        } project,
                        var left, var right, Expr.Variable token, Expr.Variable remaining, Expr.Variable saved]
                    } consume
                } head
                || !head.Accepts(item, rest, cursor) || !head.Forwards(state, left, right) || item.Name != source.Name
                || item.Name != token.Name || rest.Name != remaining.Name || saved.Name != cursor.Name
                || !HasOrdinaryClosedTryTarget(consume) || !owner.ResolvesErlangBif(project)
                || StackCursorRow.Read(b) is not { } refill || !IsEmptyListPattern(refill.Items)
                || StackCursorRow.Read(c) is not
                {
                    Cursor: Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom empty }, Erlang.Pattern.Literal { Value: Atom unset }]
                    }
                } initial
                || StackCursorRow.Read(d) is not { } last
                || ReadCursorCompletion(initial, empty, true) is not { } start
                || ReadCursorCompletion(last, empty, false) is not { } finish
                || ReadCursorRefill(refill, empty) is not { } reload
                || !HasClosedCursorPair(function, head.Push ? 6 : 1, empty))
            {
                return false;
            }

            int list = head.Push ? 5 : 0;
            int pair = head.Push ? 6 : 1;
            int extract = function.Arity;
            int exhausted = Label();
            int stopped = Label();
            int positioned = Label();
            // Neither a failed head nor a failing element/2 needs a frame.
            owner.EmitNonemptyList(list, exhausted);
            owner.Op(GetList, XRegisterTag, list);
            owner.Operand(XRegisterTag, extract);
            owner.Operand(XRegisterTag, list);
            owner.EmitCallLine(project, location);
            if (!head.Push)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    pair,
                    XRegisterTag,
                    6
                );
            }

            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, project.Function, 2));
            owner.LiteralOperand(index);
            owner.Operand(XRegisterTag, extract);
            owner.Operand(XRegisterTag, head.Push ? extract + 1 : 1);
            if (head.Push)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, extract + 2);
                EmitCursorCells(XRegisterTag, 2, 3);
                owner.EmitOrderedTailMoves([(4, extract), (0, 1), (1, extract + 1)], []);
            }
            else
            {
                owner.EmitOrderedTailMoves([(0, 2), (2, 3), (3, 4), (4, extract), (5, 0)], []);
            }

            EmitPreparedTail(consume, owner.lastEmittedLine);
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, list, failure);
            owner.EmitTuplePart(pair, 0, list);
            owner.Op(IsTuple, LabelTag, stopped);
            owner.EmitTypedRegister(list, AtomTypeBits | TupleTypeBits);
            var invalid = reload();
            Mark(stopped);
            owner.EmitTuplePart(pair, 1, list);
            owner.EmitAtomTest(list, unset.Name, positioned);
            start();
            Mark(positioned);
            finish();
            invalid?.Invoke();

            return true;
        }

        private void EmitCursorCells(int sourceTag, int first, int second)
        {
            bool saved = sourceTag == YRegisterTag;
            owner.Op(PutList, sourceTag, saved ? 5 : 0);
            owner.Operand(sourceTag, saved ? 3 : 2);
            owner.Operand(XRegisterTag, first);
            owner.Op(PutList, sourceTag, saved ? 1 : 4);
            owner.Operand(sourceTag, saved ? 2 : 3);
            owner.Operand(XRegisterTag, second);
        }

        private Action? ReadCursorCompletion(StackCursorRow row, Atom empty, bool initial)
        {
            if (!IsEmptyListPattern(row.Items))
            {
                return null;
            }

            Erlang.Pattern.Variable position;
            Erlang.Pattern.Variable? carrier = null;
            Expr body = row.Body;
            Expr.Call? lookup = null;
            Term? constant = null;
            if (initial)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: var source }, var tail]
                    }
                    || !row.Accepts(computed))
                {
                    return null;
                }

                if (row.Push)
                {
                    if (source is not Expr.Call read || !MatchesVariables(read.Arguments, row.PushSecond!)
                        || !HasOrdinaryClosedTryTarget(read))
                    {
                        return null;
                    }

                    lookup = read;
                }
                else if (!TryFoldSourceConstant(source, out constant))
                {
                    return null;
                }

                position = computed;
                body = tail;
            }
            else
            {
                var pattern = row.Cursor;
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var name, out pattern) || IsWildcard(name))
                    {
                        return null;
                    }

                    carrier = name;
                }

                if (pattern is not Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable current]
                    }
                    || !empty.Equals(tag) || !row.Accepts(current)
                    || carrier is not null && !row.Accepts(carrier, current))
                {
                    return null;
                }

                position = current;
            }

            // The entry alias pass may already have replaced an unchanged
            // pair by its binder. Require that exact binder or both fields.
            bool CarriesPosition(Expr value) => value switch
            {
                Expr.Variable reference => carrier is not null && reference.Name == carrier.Name,
                Expr.Tuple { Items: [Expr.Literal { Value: Atom kind }, Expr.Variable saved] }
                    => empty.Equals(kind) && saved.Name == position.Name,
                _ => false
            };

            if (body is not Expr.Call
                {
                    Arguments: [var state, var label, var left, var right, Expr.Call convert, var end,
                var retained]
                } exit
                || !row.Forwards(state, left, right) || !TryFoldSourceConstant(label, out var marker)
                || !MatchesVariables(convert.Arguments, position) || !IsNilExpression(end)
                || !CarriesPosition(retained)
                || !HasOrdinaryClosedTryTarget(convert) || !HasOrdinaryClosedTryTarget(exit))
            {
                return null;
            }

            return () =>
            {
                // The pure cons cells can move after the last call. The prior
                // pair stays alive only when it can be forwarded unchanged.
                int frame = row.Push ? 6 : initial ? 3 : 4;
                int live = row.Push && !initial ? 7 : 5;
                EmitFrameAllocation(live, frame);
                if (row.Push)
                {
                    if (initial)
                    {
                        EmitFrameInitialization(0, 1);
                    }
                    else
                    {
                        SaveOutgoingX(6, 0);
                    }
                }

                for (int register = 4; register >= (row.Push ? 0 : initial ? 2 : 1); register--)
                {
                    SaveOutgoingX(register, (row.Push ? 5 : 4) - register);
                }

                var at = owner.lastEmittedLine;
                if (lookup is not null)
                {
                    owner.MoveToX0(XRegisterTag, 4);
                    at = EmitBranchCall(lookup, at);
                    SaveOutgoingX(0, 0);
                }
                else if (constant is not null)
                {
                    owner.EmitConstant(constant, 0);
                }
                else if (row.Push)
                {
                    owner.MoveToX0(XRegisterTag, 5);
                }

                at = EmitBranchCall(convert, at);
                var copies = new List<(int, int)> { (4, 0) };
                var literals = new List<(int, Term)> { (1, marker), (5, Nil.Value) };
                var savedFields = new List<(int, int)> { (0, row.Push ? 4 : 2) };
                if (row.Push)
                {
                    EmitOwnedRecordHeap(2 * ConsHeapWords + (initial ? 3 : 0), 1);
                    EmitCursorCells(YRegisterTag, 1, initial ? 2 : 3);
                    copies.Add((2, 1));
                    if (initial)
                    {
                        copies.Add((3, 2));
                        owner.EmitTupleHeader(XRegisterTag, 2, 6);
                        owner.LiteralOperand(empty);
                        owner.Operand(YRegisterTag, 0);
                    }
                }
                else
                {
                    savedFields.Add((3, 0));
                    savedFields.Add((2, 1));
                    if (constant is not null)
                    {
                        literals.Add((6, new TupleTerm([empty, constant])));
                    }
                }

                if (!initial)
                {
                    savedFields.Add((6, row.Push ? 0 : 3));
                }

                owner.EmitOrderedTailMoves(copies, literals, savedFields);
                EmitProtectedProjectionTail(exit, frame, at);
            };
        }

        private Func<Action?>? ReadCursorRefill(StackCursorRow row, Atom empty)
        {
            if (row.Push)
            {
                if (row.Cursor is not AliasPattern alias || !TryReadPatternAlias(alias, out var cursor, out var shape)
                    || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Tuple { Items: [var f, var a] }, var prior] }
                    || !row.Accepts(
                        cursor,
                        f,
                        a,
                        prior
                    )
                    || row.Body is not Expr.Call { Arguments: [var nil, Expr.Variable saved, var state, var left, var right] } reload
                    || !IsNilExpression(nil) || saved.Name != cursor.Name || !row.Forwards(state, left, right)
                    || !HasOrdinaryClosedTryTarget(reload))
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 7);
                    EmitCursorCells(XRegisterTag, 0, 4);
                    owner.EmitOrderedTailMoves([(2, 1), (1, 6), (3, 0)], [(0, Nil.Value)]);
                    EmitPreparedTail(reload, owner.lastEmittedLine);

                    return null;
                };
            }

            if (row.Cursor is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable function, Erlang.Pattern.Variable args]
                    }, var previous]
                }
                || !row.Accepts(function, args, previous)
                || row.Body is not Expr.Case
                {
                    Value: Expr.Call { Function: AutoImportNames.Apply, DynamicRemote: false } invoke,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom accepted },
                                Erlang.Pattern.Variable values, Erlang.Pattern.Variable position]
                        }],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable batch, Expr.Tuple
                            {
                                Items: [
                                Expr.Tuple retained, Expr.Variable end]
                            }, var nextState, var nextLeft, var nextRight]
                        } next
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom done },
                                Erlang.Pattern.Variable last]
                        }],
                        Body: Expr.Call
                        {
                            Arguments: [var noValues, Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom stopped }, Expr.Variable atEnd]
                            },
                                var finalState, var firstStack, var secondStack]
                        } finish
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom rejected },
                                Erlang.Pattern.Variable problem, var unused]
                        }],
                        Body: Expr.Tuple { Items: [var tag, Expr.Variable reason] }
                    }
                    ]
                }
                || !MatchesVariables(invoke.Arguments, function, args)
                || invoke.Module is null && entries.ContainsKey((invoke.Function, 2))
                || (invoke.Module ?? owner.ResolveExternalModule(invoke.Function, 2)) != ErlangModuleNames.Module
                || !row.Accepts(
                    function,
                    args,
                    previous,
                    values,
                    position
                )
                || !row.Accepts(
                    function,
                    args,
                    previous,
                    last
                ) || !row.Accepts(
                    function,
                    args,
                    previous,
                    problem,
                    unused
                )
                || accepted.Equals(rejected) || !MatchesVariables(retained.Items, function, args)
                || batch.Name != values.Name || end.Name != position.Name || !row.Forwards(nextState, nextLeft, nextRight)
                || !IsNilExpression(noValues) || !empty.Equals(stopped) || atEnd.Name != last.Name
                || !row.Forwards(finalState, firstStack, secondStack) || !TryFoldSourceConstant(tag, out var result)
                || reason.Name != problem.Name || !HasOrdinaryClosedTryTarget(next) || !HasOrdinaryClosedTryTarget(finish))
            {
                return null;
            }

            return () =>
            {
                const int frame = 4;
                int triple = Label();
                int success = Label();
                int error = Label();
                int pair = Label();
                int bad = Label();
                EmitFrameAllocation(5, frame);
                SaveOutgoingX(0, 0);
                for (int register = 4; register >= 2; register--)
                {
                    SaveOutgoingX(register, 5 - register);
                }

                owner.EmitTuplePart(0, 0, 0);
                EmitSavedRecordField(0, 1, 1);
                var at = EmitBranchCall(invoke with
                {
                    Module = ErlangModuleNames.Module
                }, owner.lastEmittedLine);
                owner.EmitTupleArityDispatch(bad, [(2, pair), (3, triple)]);
                Mark(triple);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                EmitTagPair(
                    1,
                    accepted,
                    success,
                    rejected,
                    error,
                    bad
                );
                Mark(success);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTuplePart(0, 2, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([(0, 2)], [], [(4, 1), (3, 2), (2, 3)]);
                EmitProtectedProjectionTail(next, frame, at);
                Mark(error);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(result);
                owner.Operand(XRegisterTag, 2);
                owner.EmitFrameReturn(frame);
                Mark(pair);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, done.Name, bad);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(empty);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([], [(0, Nil.Value)], [(4, 1), (3, 2), (2, 3)]);
                EmitProtectedProjectionTail(finish, frame, at);

                return () =>
                {
                    Mark(bad);
                    EmitCaseEnd(at);
                };
            };
        }
    }
}
