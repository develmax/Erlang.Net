using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The result of get/1 is another X value, not a call boundary.
        // As in place_frames, a terminal arm dominates all its descendants.
        // Plan both arms before writing code so that shared continuations,
        // repeated bindings and unsupported transfers retain the general path.
        private bool TryEmitLookupLeaves(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                    {
                        Guard: null, Patterns: var arguments, Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [var key] } read,
                            Clauses: [
                            { Guard: null, Patterns: [var test], Body: var taken },
                            { Guard: null, Patterns: [var other], Body: var rejected }
                        ]
                        }
                    }] || !owner.ResolvesErlangBif(read))
            {
                return false;
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < arguments.Count; i++)
            {
                if (arguments[i] is not Erlang.Pattern.Any && !IsWildcard(arguments[i])
                    && (arguments[i] is not Erlang.Pattern.Variable input || !inputs.TryAdd(input.Name, i)))
                {
                    return false;
                }
            }

            if (other is not Erlang.Pattern.Any && !IsWildcard(other) && (other is not Erlang.Pattern.Variable fallback || inputs.ContainsKey(fallback.Name)))
            {
                return false;
            }

            Term? literalKey = null;
            if (key is not Expr.Variable variable || !inputs.TryGetValue(variable.Name, out int source))
            {
                if (!TryFoldSourceConstant(key, out literalKey))
                {
                    return false;
                }

                source = -1;
            }

            int compared = -1;
            if (test is not Erlang.Pattern.Literal
                && (test is not Erlang.Pattern.Variable bound || !inputs.TryGetValue(bound.Name, out compared)))
            {
                return false;
            }

            // get/1 reads the key before writing its result. A dead key
            // may share that register, but a bound test operand or a value
            // reachable on either outgoing edge must survive the read.
            var live = new HashSet<int>();
            if (compared >= 0)
            {
                live.Add(compared);
            }

            foreach (var item in LocalFunctionEntries.Walk(taken).Concat(LocalFunctionEntries.Walk(rejected)).OfType<Expr.Variable>())
            {
                if (inputs.TryGetValue(item.Name, out int index))
                {
                    live.Add(index);
                }
            }

            int result = 0;
            while (live.Contains(result))
            {
                result++;
            }

            Action? success = PlanLeaf(taken, null);
            Action? failure = PlanLeaf(rejected, other as Erlang.Pattern.Variable);
            if (success is null || failure is null)
            {
                return false;
            }

            int next = Label();
            owner.EmitDictionaryLookup(result, literalKey, source);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, result);
            if (test is Erlang.Pattern.Literal literal)
            {
                owner.LiteralOperand(literal.Value);
            }
            else
            {
                owner.Operand(XRegisterTag, compared);
            }

            success();
            Mark(next);
            failure();

            return true;

            Action? PlanLeaf(Expr body, Erlang.Pattern.Variable? alias)
            {
                if (body is Expr.Variable answer && Register(answer, out int register))
                {
                    return () =>
                    {
                        if (register != 0)
                        {
                            owner.MoveToX0(XRegisterTag, register);
                        }

                        owner.instructions.WriteByte(Return);
                    };
                }

                if (TryFoldSourceConstant(body, out var constant))
                {
                    return () => owner.EmitLiteralReturn(constant);
                }

                if (body is Expr.Call tail && TryResolveOrdinaryCallTarget(tail, out _, allowControlTransfer: true))
                {
                    var moves = new List<(int Destination, int Source)>();
                    var constants = new List<(int Destination, Term Value)>();
                    for (int i = 0; i < tail.Arguments.Count; i++)
                    {
                        var argument = tail.Arguments[i];
                        if (argument is Expr.Variable value && Register(value, out int from))
                        {
                            if (i != from)
                            {
                                moves.Add((i, from));
                            }
                        }
                        else if (TryFoldSourceConstant(argument, out var term))
                        {
                            constants.Add((i, term));
                        }
                        else
                        {
                            return null;
                        }
                    }

                    return () =>
                    {
                        owner.EmitArgumentMoves(moves, constants);
                        EmitPreparedTail(tail, location);
                    };
                }

                // The value used by the second call may die exactly when
                // the producer result needs its slot. Keep its last use in X.
                if (body is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call producer },
                            Expr.Call { Arguments: [var first, Expr.Variable second] } consumer,
                            Expr.Variable returned
                        ]
                    } || IsWildcard(target) || inputs.ContainsKey(target.Name) || target.Name == alias?.Name
                    || second.Name != target.Name || returned.Name != target.Name
                    || !TryResolveOrdinaryCallTarget(consumer, out _)
                    || !(IsOrdinaryProducer(producer) || producer is { Function: AutoImportNames.MakeRef, Arguments.Count: 0 }
                        && owner.ResolvesErlangBif(producer))
                    || ReadConstantArguments(producer.Arguments) is not { } parameters)
                {
                    return null;
                }

                Term? fixedInput = null;
                int saved = -1;
                if ((first is not Expr.Variable argumentValue || !Register(argumentValue, out saved))
                    && !TryFoldSourceConstant(first, out fixedInput))
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(fixedInput is null ? saved + 1 : 0, 1);
                    if (fixedInput is null)
                    {
                        SaveOutgoingX(saved, 0);
                    }
                    else
                    {
                        EmitFrameInitialization(0, 1);
                    }

                    for (int index = parameters.Length - 1; index >= 0; index--)
                    {
                        owner.EmitConstant(parameters[index], index);
                    }

                    var previous = EmitBranchCall(producer, location);
                    if (fixedInput is null)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        SaveOutgoingX(0, 0);
                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        SaveOutgoingX(0, 0);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        owner.EmitConstant(fixedInput, 0);
                    }

                    EmitBranchCall(consumer, previous);
                    owner.MoveToX0(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };

                bool Register(Expr.Variable value, out int index)
                {
                    if (value.Name == alias?.Name && !IsWildcard(alias))
                    {
                        index = result;

                        return true;
                    }

                    return inputs.TryGetValue(value.Name, out index);
                }
            }
        }

        private bool TryEmitDictionaryLookupBranch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call { Arguments: [var a, var b] } create, var answer]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Call use }]
                        }
                    }]
                || !owner.ResolvesErlangBif(lookup) || !DistinctBindings(input, found) || !MatchesVariables(use.Arguments, found, input)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(use, out _)
                || !TryFoldSourceConstant(a, out var first) || !TryFoldSourceConstant(b, out var second)
                || !TryFoldSourceConstant(answer, out var done))
                return false;

            int present = Label();
            owner.EmitDictionaryLookup(1, key.Value);
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(missing.Value);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(second, 1);
            owner.EmitConstant(first, 0);
            EmitBranchCall(create, location);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(0);
            Mark(present);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(use, location);

            return true;
        }

        private bool TryEmitBoundedDictionaryList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [_, .., _] cells }],
                                Body: Expr.Call { Arguments: [Expr.Literal full, Expr.List { Tail: null } bounded] } replace
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable previous], Body: Expr.Call
                                {
                                    Arguments: [Expr.Literal other,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }]
                                } extend
                            }]
                        }
                    }]
                || !owner.ResolvesErlangBif(lookup) || !DistinctBindings(input, previous) || !IndependentVariables(cells, input)
                || item.Name != input.Name || tail.Name != previous.Name || cells.Count >= FirstReservedXRegister - 2
                || !TryResolveOrdinaryCallTarget(replace, out _) || !TryResolveOrdinaryCallTarget(extend, out _))
                return false;

            var retained = cells.Take(cells.Count - 1).Cast<Erlang.Pattern.Variable>().Prepend(input).ToArray();
            if (!DistinctBindings(retained) || !MatchesVariables(bounded.Items, retained))
                return false;

            int fallback = Label();
            owner.EmitDictionaryLookup(1, key.Value);
            int cursor = 1;
            for (int i = 1; i < cells.Count; i++)
            {
                owner.EmitNonemptyList(cursor, fallback);
                owner.EmitListParts(
                    cursor,
                    XRegisterTag,
                    Slot(i),
                    XRegisterTag,
                    3
                );
                cursor = 3;
            }
            owner.EmitNonemptyList(cursor, fallback);
            owner.Op(GetTail, XRegisterTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            EmitProjectionTest(IsNil, cursor, fallback);
            EmitOwnedRecordHeap(cells.Count * 2, Slot(cells.Count - 1) + 1);
            for (int i = cells.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, Slot(i)), i == cells.Count - 1 ? null : 1, 1);
            }
            owner.EmitConstant(full.Value, 0);
            EmitPreparedTail(replace, location);
            Mark(fallback);
            EmitOwnedRecordHeap(2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(other.Value, 0);
            EmitPreparedTail(extend, location);

            return true;

            static int Slot(int i) => i < 2 ? i * 2 : i + 2;
        }

        private bool HasTupleRelay(FunctionDefinition function, int column)
        {
            var active = new HashSet<(string Name, int Arity, int Position)>();
            bool seeded = false;

            return Prove(function, column) && seeded;

            bool Seed()
            {
                seeded = true;

                return true;
            }

            bool Prove(FunctionDefinition target, int position)
            {
                var key = (target.Name, target.Arity, position);
                if (!active.Add(key))
                    return true;

                bool proved = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[position] is Expr.Tuple)
                        return Seed();

                    if (call.Arguments[position] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                        return false;

                    foreach (var arm in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(arm, call))
                            continue;

                        if (arm.Body is Expr.Sequence block)
                        {
                            foreach (var item in block.Items)
                            {
                                if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, call)))
                                    break;

                                if (item is Expr.Match { Pattern: Erlang.Pattern.Variable destination, Value: Expr.Tuple }
                                    && destination.Name == input.Name)
                                    return Seed();
                            }
                        }

                        int index = Array.FindIndex(arm.Patterns.ToArray(),
                            pattern => pattern is Erlang.Pattern.Variable variable && variable.Name == input.Name);

                        return index >= 0 && Prove(caller, index);
                    }

                    return false;
                }
                );
                active.Remove(key);

                return proved;
            }
        }

        private bool TryEmitRelayedPairSearch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable name, Erlang.Pattern.Variable value]
                        }], Tail: { } unused
                    },
                            Erlang.Pattern.Variable key], Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var dropped], Tail: Erlang.Pattern.Variable rest },
                            Erlang.Pattern.Variable token], Body: Expr.Call more
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var end }]
                || key.Name != name.Name || result.Name != value.Name || !DistinctBindings(key, value) || !IndependentVariables([unused], key, value)
                || !DistinctBindings(rest, token) || !IndependentVariables([dropped], rest, token) || !MatchesVariables(more.Arguments, rest, token)
                || !TryResolveOrdinaryCallTarget(more, out _) || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(end, out var answer)
                || !HasTupleRelay(function, 1))
                return false;

            int done = Label();
            int miss = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(2, 2, miss);
            owner.EmitTuplePart(2, 0, 3);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTuplePart(2, 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            EmitPreparedTail(more, location);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitConstant(answer, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
