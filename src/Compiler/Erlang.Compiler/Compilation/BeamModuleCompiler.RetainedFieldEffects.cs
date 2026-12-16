using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedFieldEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, var shape],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prior,
                            Value: Expr.Call { Arguments: [Expr.Variable receiver, var start] } load
                        },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.Variable context, var mode,
                                    Expr.Call { Arguments: [Expr.Variable accumulated, Expr.Variable field] } merge
                                ]
                        } save,
                            Expr.Call
                        {
                            Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable detail] }]
                        } finish
                        ]
                    }
                },
                {
                    Guard: Expr.GuardAlternatives { Items.Count: >= 2 } alternatives,
                    Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable current,
                            Value: Expr.Call { Arguments: [Expr.Variable address, var key] } read
                        },
                            Expr.Call join
                        ]
                    }
                } other
            ]
                || ReadEventRecord(shape) is not { Alias: null } record
                || !DistinctBindings(state, prior) || record.Fields.ContainsKey(state.Name)
                || record.Fields.ContainsKey(prior.Name) || receiver.Name != state.Name || context.Name != state.Name
                || accumulated.Name != prior.Name || !record.Fields.TryGetValue(field.Name, out int payload)
                || !record.Fields.TryGetValue(detail.Name, out int retained) || retained == payload
                || !DistinctBindings(target, data, current) || address.Name != target.Name
                || !MatchesVariables(join.Arguments, current, data)
                || !TryFoldSourceConstant(start, out var input) || !TryFoldSourceConstant(mode, out var output)
                || !TryFoldSourceConstant(key, out var selector)
                || !TryResolveOrdinaryCallTarget(load, out var readModule)
                || !TryResolveOrdinaryCallTarget(merge, out var mergeModule)
                || !TryResolveOrdinaryCallTarget(save, out var saveModule)
                || !TryResolveOrdinaryCallTarget(finish, out var finalModule, allowControlTransfer: true)
                || !TryResolveOrdinaryCallTarget(read, out var lookupModule)
                || !TryResolveOrdinaryCallTarget(join, out var joinModule))
            {
                return false;
            }

            var tests = new List<byte>();
            foreach (var alternative in alternatives.Items)
            {
                if (ReadEntryTypeGuard(other, alternative) is not { Register: 1 } test)
                {
                    return false;
                }

                tests.Add(test.Opcode);
            }

            int fallback = Label();
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                fallback
            );
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            EmitRangeProjection(1, retained, 0);
            owner.EmitConstant(input, 1);
            var at = EmitBranchCall(load with
            {
                Module = readModule
            }, location);

            // Only the detail and state are live after the payload is
            // extracted. Reuse the final read of each slot to move the
            // surviving detail up before dropping the bottom of the frame.
            owner.EmitTuplePart(
                1,
                payload,
                1,
                YRegisterTag
            );
            ShiftRetainedSlot(2);
            at = EmitBranchCall(merge with
            {
                Module = mergeModule
            }, at);
            owner.EmitOrderedTailMoves([(2, 0)], [(1, output)], [(0, 1)]);
            ShiftRetainedSlot(1);
            at = EmitBranchCall(save with
            {
                Module = saveModule
            }, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                finalModule,
                [],
                []
            ), at, 1);

            Mark(fallback);
            int ready = Label();
            foreach (byte opcode in tests.SkipLast(1))
            {
                int next = Label();
                EmitProjectionTest(opcode, 1, next);
                JumpTo(ready);
                Mark(next);
            }
            EmitProjectionTest(tests[^1], 1, failure);
            Mark(ready);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitConstant(selector, 1);
            at = EmitBranchCall(read with
            {
                Module = lookupModule
            }, location);
            ReloadOutgoingY(0, 1);
            EmitPreparedFrameTail(new EntryCall(
                join,
                joinModule,
                [],
                []
            ), at, 1);

            return true;

            void ShiftRetainedSlot(int remaining)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, remaining);
            }
        }
    }
}
