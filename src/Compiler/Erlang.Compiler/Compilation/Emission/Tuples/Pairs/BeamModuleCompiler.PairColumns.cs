using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedPairField(Expr.Call Transform, int Input, Expr.Call Invalid);

        private MappedPairField? ReadMappedPairField(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.IsStrictRecursiveListMapper || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                        Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Call transform, Expr.Variable retained] }], Tail: Expr.Call recur
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [var any], Tail: Erlang.Pattern.Variable rest
                    }], Body: Expr.Call skip
                },
                { Guard: null, Patterns: [var empty], Body: var exhausted },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable invalid], Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: ErlangModuleNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } }, Expr.Variable cause]
                        }]
                    } error
                }]
                || !DistinctBindings(left, right, tail) || !IsWildcard(any) || IsWildcard(rest)
                || !IsEmptyListPattern(empty) || !IsNilExpression(exhausted) || IsWildcard(invalid) || cause.Name != invalid.Name
                || !IsThreadEdge(recur, function) || !MatchesVariables(recur.Arguments, tail)
                || !IsThreadEdge(skip, function) || !MatchesVariables(skip.Arguments, rest)
                || !TryResolveOrdinaryCallTarget(transform, out _))
            {
                return null;
            }

            if (MatchesVariables(transform.Arguments, left) && retained.Name == right.Name)
            {
                return new(transform, 0, error);
            }

            return MatchesVariables(transform.Arguments, right) && retained.Name == left.Name ? new(transform, 1, error) : null;
        }

        private bool TryEmitMappedPairField(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || ReadMappedPairField(function) is not { } plan
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            // The skip arm needs only the new cursor. The frame starts after
            // both tests, and the second projection can go straight to Y.
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, skip);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(1, plan.Input, 0);
            SaveRequestField(1, 1 - plan.Input, 0);
            var at = EmitBranchCall(plan.Transform, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            if (at != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (YRegisterTag, 0));
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            var invalid = CallLocation(plan.Invalid, location);
            owner.EmitMappingEnd(empty, Label(), invalid == location ? null : invalid);

            return true;
        }

        // Prove the list at every entry, including calls through an earlier
        // cursor's tail. A recursive edge alone cannot establish the element
        // type, and a bare list guard cannot establish the tuple width.
        private bool HasCompletePairRows(FunctionDefinition function, int column)
        {
            if (owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            var work = new Stack<(FunctionDefinition Target, int Argument)>();
            var visited = new HashSet<(string Name, int Arity, int Argument)>();
            bool seeded = false;
            work.Push((function, column));
            while (work.TryPop(out var task))
            {
                if (!visited.Add((task.Target.Name, task.Target.Arity, task.Argument)))
                {
                    continue;
                }
                if (!HasOnlyLocalCalls(task.Target, task.Target.Arity, (caller, call) => Accept(caller, call, task.Argument)))
                {
                    return false;
                }
            }

            return seeded;

            bool Accept(FunctionDefinition caller, Expr.Call call, int index)
            {
                if (HasKnownArgumentBinding(
                    caller,
                    call,
                    index,
                    ProducesPairs
                ))
                {
                    seeded = true;

                    return true;
                }

                if (call.Arguments[index] is not Expr.Variable input)
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(row, call))
                    {
                        continue;
                    }
                    for (int i = 0; i < row.Patterns.Count; i++)
                    {
                        if (row.Patterns[i] is Erlang.Pattern.List
                            {
                                Items.Count: > 0, Tail: Erlang.Pattern.Variable tail
                            } && !IsWildcard(tail) && tail.Name == input.Name)
                        {
                            work.Push((caller, i));

                            return true;
                        }
                    }
                }

                return false;
            }

            bool ProducesPairs(Expr value)
            {
                if (value is Expr.ListComprehension { Items: [Expr.Tuple { Items.Count: 2 }] })
                {
                    return true;
                }

                return value is Expr.Call producer && HasOrdinaryClosedTryTarget(producer)
                    && (ReadMappedPairField(localFunctions[(producer.Function, producer.Arguments.Count)]) is not null
                        || owner.HasRecursiveTupleListResult(
                            producer,
                            localFunctions,
                            2,
                            null
                        ));
            }
        }

        private static bool ReadPairCell(
            Erlang.Pattern item,
            out Erlang.Pattern.Variable key,
            out Erlang.Pattern.Variable value,
            out Erlang.Pattern.Variable tail
        )
        {
            key = value = tail = null!;
            if (item is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                    Tail: Erlang.Pattern.Variable rest
                } || !DistinctBindings(first, second, rest))
            {
                return false;
            }

            key = first;
            value = second;
            tail = rest;

            return true;
        }

        private bool TryEmitCarriedPairRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (1 or 2)
                || function.Clauses is not [
                { Guard: null, Patterns: [.., var cell], Body: var body } row,
                { Guard: null, Patterns: [.., var nil], Body: var done } terminal]
                || !IsEmptyListPattern(nil) || !IsNilExpression(done)
                || !IndependentVariables(terminal.Patterns.SkipLast(1))
                || !ReadPairCell(
                    cell,
                    out var key,
                    out var value,
                    out var rest
                ))
            {
                return false;
            }

            Expr.Call? skip = null;
            if (function.Arity == 2)
            {
                if (row.Patterns[0] is not Erlang.Pattern.Variable previous || !DistinctBindings(
                    key,
                    value,
                    rest,
                    previous
                )
                    || body is not Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable old, Right: Expr.Variable next
                            },
                            Body: Expr.Call omit
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var retained }]
                    }
                    || old.Name != previous.Name || next.Name != key.Name
                    || !IsThreadEdge(omit, function) || !MatchesVariables(omit.Arguments, previous, rest))
                {
                    return false;
                }

                skip = omit;
                body = retained;
            }

            if (body is not Expr.List { Items: [Expr.Tuple pair], Tail: Expr.Call continuation }
                || !MatchesVariables(pair.Items, key, value) || !MatchesVariables(continuation.Arguments, key, rest)
                || !TryResolveOrdinaryCallTarget(continuation, out _)
                || !HasCompletePairRows(function, function.Arity - 1))
            {
                return false;
            }

            // Rebuilding exactly the projected fields is an identity. Save
            // the original pair, and project only the key used by the call.
            int empty = Label();
            owner.EmitNonemptyList(function.Arity - 1, empty);
            if (skip is null)
            {
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitSavedRecordField(0, 0, 0);
            }
            else
            {
                int keep = Label();
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitTuplePart(2, 0, 3);
                owner.Op(ExactEqualTest, LabelTag, keep);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitPreparedTail(skip, location);
                Mark(keep);
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(2, 0);
                owner.MoveToX0(XRegisterTag, 3);
            }

            EmitBranchCall(continuation, location);
            EmitSavedConsResult();
            Mark(empty);
            if (skip is not null)
            {
                owner.EmitConstant(Nil.Value, 0);
            }
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitExpandedPairFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var cell, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Call { Arguments: [Expr.Variable tail, Expr.Call step] } recur
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable saved], Body: Expr.Variable result }]
                || !IsEmptyListPattern(nil) || IsWildcard(saved) || result.Name != saved.Name
                || !ReadPairCell(
                    cell,
                    out var key,
                    out var value,
                    out var rest
                )
                || !DistinctBindings(
                    key,
                    value,
                    rest,
                    accumulator
                ) || tail.Name != rest.Name || !IsThreadEdge(recur, function)
                || !MatchesVariables(
                    step.Arguments,
                    key,
                    value,
                    accumulator
                ) || !TryResolveOrdinaryCallTarget(step, out _)
                || !HasCompletePairRows(function, 0))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(2, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            // Keep X0 until its last projection. Rotate the last temporary
            // into the lead position after projecting both fields.
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            for (int i = step.Arguments.Count - 1; i > 0; i--)
            {
                owner.Op(Swap, XRegisterTag, i - 1);
                owner.Operand(XRegisterTag, i);
            }
            var at = EmitBranchCall(step, location);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            EmitRetiredBranch(recur, 1, at);
            Mark(empty);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
