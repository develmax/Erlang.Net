using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedTupleChoices(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b], Body: Expr.Case
                    {
                        Value: Expr.Tuple
                        {
                            Items: [
                        Expr.Call { Arguments: [Expr.Variable left] } first,
                        Expr.Call { Arguments: [Expr.Variable right] } second]
                        },
                        Clauses: [
                        { Guard: null, Patterns: [AliasPattern both], Body: Expr.Variable unchanged },
                        var leftOnly,
                        var rightOnly,
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable x, Pattern.Variable y] }],
                            Body: Expr.Tuple
                            {
                                Items: [
                              Expr.Tuple { Items: [Expr.Variable vx, var defaultLeft] },
                              Expr.Tuple { Items: [Expr.Variable vy, var defaultRight] }]
                            }
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                a,
                b,
                x,
                y
            ) || left.Name != a.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryReadPatternAlias(both, out var alias, out var pattern)
                || pattern is not Pattern.Tuple { Items: [Pattern.Tuple { Items.Count: 2 } p, Pattern.Tuple { Items.Count: 2 } q] }
                || unchanged.Name != alias.Name || !DistinctBindings(a, b, alias)
                || vx.Name != x.Name || vy.Name != y.Name || !TryFoldSourceConstant(defaultLeft, out var fillLeft)
                || !TryFoldSourceConstant(defaultRight, out var fillRight))
            {
                return false;
            }

            var bound = new HashSet<string> { a.Name, b.Name, alias.Name };
            foreach (var item in p.Items.Concat(q.Items))
            {
                if (item is not Erlang.Pattern.Any && (item is not Pattern.Variable field || !IsWildcard(field) && !bound.Add(field.Name)))
                {
                    return false;
                }
            }

            int leftField = SharedPairField(leftOnly, 0);
            int rightField = SharedPairField(rightOnly, 1);
            if (leftField < 0 || rightField < 0)
            {
                return false;
            }

            // Evaluate both operands before testing either result. Keep
            // the matching operand intact on single and double hits.
            int leftHit = Label();
            int leftMiss = Label();
            int neither = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(second, at);
            EmitTupleShapeTest(
                YRegisterTag,
                0,
                2,
                leftMiss
            );
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                leftHit
            );
            EmitOwnedRecordHeap(3, 1);
            Finish(YRegisterTag, 0);

            Mark(leftHit);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(
                0,
                leftField,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Finish(YRegisterTag, 0);

            Mark(leftMiss);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                neither
            );
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, rightField, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Finish(XRegisterTag, 1);

            Mark(neither);
            EmitOwnedRecordHeap(9, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(fillLeft);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(fillRight);
            Finish(XRegisterTag, 1);

            return true;

            int SharedPairField(Clause row, int side)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items.Count: 2 } inputs],
                        Body: Expr.Tuple { Items.Count: 2 } outputs
                    }
                    || inputs.Items[side] is not Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }
                    || inputs.Items[1 - side] is not Pattern.Variable other || !DistinctBindings(
                        a,
                        b,
                        key,
                        value,
                        other
                    )
                    || outputs.Items[side] is not Expr.Tuple pair || !MatchesVariables(pair.Items, key, value)
                    || outputs.Items[1 - side] is not Expr.Tuple { Items: [Expr.Variable original, Expr.Variable shared] }
                    || original.Name != other.Name)
                {
                    return -1;
                }

                return shared.Name == key.Name ? 0 : shared.Name == value.Name ? 1 : -1;
            }

            void Finish(int tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(tag, register);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitForwardedRecordFields(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable record, Pattern.Variable context], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] },
                            Value: Expr.Call
                            {
                                Arguments: [
                            Expr.RecordAccess { Value: Expr.Variable first } left,
                            Expr.RecordAccess { Value: Expr.Variable second } right]
                            } select
                        },
                    Expr.Call { Arguments: var args } forward
                ]
                    }
                }
            ] || !DistinctBindings(
                record,
                context,
                a,
                b
            ) || !MatchesVariables(
                args,
                record,
                a,
                b,
                context
            )
                || record.Name != first.Name || record.Name != second.Name || left.Name != right.Name || left.Arity != right.Arity
                || !HasOrdinaryClosedTryTarget(select) || !HasFixedTupleCallResult(select, 2)
                || !TryResolveOrdinaryCallTarget(forward, out var target))
            {
                return false;
            }

            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                Term.A(left.Name),
                left.Arity
            );
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(0, left.Index, 0);
            owner.EmitTuplePart(
                1,
                right.Index,
                1,
                YRegisterTag
            );
            var at = EmitBranchCall(select, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                forward,
                target,
                [],
                []
            ), at, 2);
            Mark(bad);
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitProjectedTupleReplacement(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source] } read,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Tuple updated },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable same }
                    ]
                    }
                }
            ] || !DistinctBindings(input, other) || source.Name != input.Name || same.Name != other.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || tuple.Items.Count != updated.Items.Count
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int selected = -1;
            Expr.Call? edit = null;
            var bound = new HashSet<string> { input.Name };
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Pattern.Variable field || !BindOnce(bound, field))
                {
                    return false;
                }

                if (updated.Items[i] is Expr.Variable value && value.Name == field.Name)
                {
                    continue;
                }

                if (edit is not null || updated.Items[i] is not Expr.Call { Arguments: [Expr.Variable argument] } call
                    || argument.Name != field.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                edit = call;
                selected = i;
            }

            if (edit is null)
            {
                return false;
            }

            // Keep the whole selector across the update. The other edge
            // returns the original X0, even when the value is not a tuple.
            int unchanged = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                tuple.Items.Count,
                unchanged
            );
            owner.EmitTuplePart(0, selected, 0);
            EmitBranchCall(edit, at);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            int next = 1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (i != selected)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        next++,
                        YRegisterTag
                    );
                }
            }

            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            next = 1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                owner.Operand(XRegisterTag, i == selected ? 0 : next++);
            }
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPairedProjectionCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call { Arguments.Count: 0 } load },
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: var second }, ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } closure },
                    Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call { Module: null, DynamicRemote: false } convert },
                    Expr.Call { Arguments: [var constant, Expr.Tuple { Items: [var left, var right] }] } send,
                    var result]
                        } body
                    }]
                || !DistinctBindings(
                    source,
                    saved,
                    next,
                    binding,
                    mapped
                )
                || !TryResolveOrdinaryCallTarget(load, out _) || !TryResolveOrdinaryCallTarget(send, out _)
                || !(owner.layoutProbeSource ?? owner).filteredTupleClosureTargets.ContainsKey((convert.Function, convert.Arguments.Count))
                || !TryFoldSourceConstant(constant, out var identifier) || !TryFoldSourceConstant(result, out var terminal)
                || ReadProjectionChain(first, source.Name) is not { } preserve
                || ReadProjectionChain(second, source.Name) is not { } stream
                || ReadProjectionChain(left, saved.Name) is not { } projectLeft
                || ReadProjectionChain(right, mapped.Name) is not { } projectRight)
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { source.Name, saved.Name, next.Name, binding.Name, mapped.Name };
            var chains = new List<EntryCall[]> { stream };
            var incoming = next;
            foreach (var step in body.Items.Skip(3).SkipLast(4))
            {
                if (step is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var rhs }
                    || IsWildcard(output) || !names.Add(output.Name) || ReadProjectionChain(rhs, incoming.Name) is not { } calls)
                    return false;

                incoming = output;
                chains.Add(calls);
            }

            if (!MatchesVariables(convert.Arguments, incoming, binding)
                || ClosureCaptures.Capture(closure, names.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count != 0)
                return false;

            // A single stack root holds the unused input, then each left
            // projection. The closure is built only after the stream succeeds.
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(load, location);
            SaveOutgoingX(0, 0);
            at = EmitProjectionChain(preserve, at);
            Exchange();
            foreach (var chain in chains)
                at = EmitProjectionChain(chain, at);

            owner.EmitClosureAllocation(0, 1, 1);
            EmitOrderedCapture(closure, 1);
            at = EmitBranchCall(convert, at);
            Exchange();
            at = EmitProjectionChain(projectLeft, at);
            Exchange();
            at = EmitProjectionChain(projectRight, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 0));
            EmitRangeTrim(1, 0);
            owner.EmitConstant(identifier, 0);
            EmitBranchCall(send, at);
            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Exchange()
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
