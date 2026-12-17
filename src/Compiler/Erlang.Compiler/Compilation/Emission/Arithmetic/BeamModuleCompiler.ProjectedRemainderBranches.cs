using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedRemainderBranches(FunctionDefinition function)
        {
            if (function.Arity != 3 || ReadDominatedRecordCase(function) is not { } state
                || ReadPairInspection(state.Choice, state.Bound) is not { Read.Arguments: [Expr.Variable shared] } pair
                || !state.Record.Fields.TryGetValue(shared.Name, out int source) || !HasFixedTupleCallResult(pair.Read, 2)
                || pair.Otherwise is not { Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                || !BindOnce(state.Bound, other) || other.Name != identity.Name
                || SkipIgnoredLiterals(pair.Body) is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Variable checkedTuple } match,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable choice,
                        Value: Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Remainder,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus,
                                    Left: Expr.Variable start, Right: Expr.Literal { Value: Integer increment }
                                } sum,
                                Right: Expr.Variable size
                            } rem,
                            Clauses: [
                            {
                                Patterns: [var any],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater, Left: Expr.Variable lhs, Right: Expr.Variable rhs
                                },
                                Body: Expr.Literal { Value: Integer initial }
                            },
                            {
                                Patterns: [Erlang.Pattern.Literal { Value: Integer marker }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater, Left: Expr.Variable high,
                                    Right: Expr.Literal { Value: Integer lower }
                                },
                                Body: Expr.Variable top
                            },
                            {
                                Patterns: [Erlang.Pattern.Variable saved],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable x, Right: Expr.Variable y
                                },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable key,
                                        Value: Expr.Call { Arguments: [Expr.Variable root, Expr.Binary repeat] } build
                                    },
                                                Expr.Case
                                    {
                                        Value: Expr.Call test,
                                        Clauses: [
                                        {
                                            Guard: null,
                                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, var discard] }],
                                            Body: Expr.Binary redo
                                        },
                                        { Guard: null, Patterns: [var skip], Body: Expr.Variable original }
                                                    ]
                                    }
                                            ]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable pass }
                                ]
                        }
                    },
                        Expr.Case
                    {
                        Value: Expr.Tuple { Items: [Expr.Variable compare, Expr.Variable next] },
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [var first, Erlang.Pattern.Literal { Value: Integer stop }] }],
                            Body: Expr.Tuple { Items: [Expr.Variable old, Expr.Literal end] }
                        },
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [var second, Erlang.Pattern.Variable equal] }],
                            Body: Expr.Tuple { Items: [Expr.Variable previous, Expr.Literal same] }
                        },
                        { Guard: null, Patterns: [var remaining], Body: Expr.Call tail }
                            ]
                    }
                    ]
                }
                || checkedTuple.Name != pair.Value.Name || !state.Record.Fields.TryGetValue(start.Name, out int current)
                || !state.Record.Fields.TryGetValue(compare.Name, out int sentinel)
                || !IsEffectWildcard(any) || !IsEffectWildcard(discard) || !IsEffectWildcard(skip)
                || !IsEffectWildcard(first) || !IsEffectWildcard(second) || !IsEffectWildcard(remaining)
                || lhs.Name != start.Name || rhs.Name != size.Name || high.Name != size.Name || top.Name != size.Name
                || x.Name != start.Name || y.Name != size.Name || root.Name != shared.Name
                || !SameSum(repeat, start.Name, increment) || !SameSum(redo, start.Name, increment)
                || !MatchesVariables(test.Arguments, key) || original.Name != saved.Name || pass.Name != fallback.Name
                || equal.Name != compare.Name || next.Name != choice.Name || old.Name != state.Inputs[0].Name
                || previous.Name != old.Name || TermOrder.Compare(end.Value, same.Value, exact: true) != 0
                || !MatchesVariables(
                    tail.Arguments,
                    state.Inputs[0],
                    state.Inputs[1],
                    choice,
                    state.Inputs[2]
                )
                || !TryResolveOrdinaryCallTarget(tail, out var tm) || !TryResolveOrdinaryCallTarget(build, out var bm)
                || !TryResolveOrdinaryCallTarget(test, out var probe))
            {
                return false;
            }

            int offset = -1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                {
                    continue;
                }

                if (tuple.Items[i] is not Erlang.Pattern.Variable local || !BindOnce(state.Bound, local))
                {
                    return false;
                }
                if (local.Name == size.Name)
                {
                    offset = i;
                }
            }

            if (offset < 0 || choice.Name == fallback.Name || state.Bound.Contains(fallback.Name) || !DistinctBindings(fallback)
                || !BindOnce(
                    state.Bound,
                    choice,
                    saved,
                    key
                ))
            {
                return false;
            }

            int checkMarker = Label();
            int checkEqual = Label();
            int unchanged = Label();
            int join = Label();
            int finish = Label();
            int advance = Label();
            int miss = Label();
            int invalid = Label();
            EmitFrameAllocation(3, 7);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            SaveOutgoingX(0, 6);
            EmitRangeProjection(0, source, 3);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(pair.Read, location);
            EmitProvenTupleTag(
                0,
                pair.Tag,
                2,
                miss
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleArityGuard(0, tuple.Items.Count, invalid);
            owner.Op(GetTupleElement, YRegisterTag, 6);
            owner.Operand(BeamWire.UnsignedTag, current);
            owner.Operand(YRegisterTag, 2);
            owner.EmitArithmeticLine(sum.SourceLine, ref at);
            EmitPayloadArithmetic(
                sum,
                0,
                1,
                () => owner.Operand(YRegisterTag, 2),
                () => owner.LiteralOperand(increment),
                1
            );
            EmitRangeProjection(0, offset, 1);
            owner.EmitArithmeticLine(rem.SourceLine, ref at);
            EmitPayloadArithmetic(
                rem,
                0,
                2,
                () => owner.EmitTypedRegister(1, NumberTypeBits),
                () => owner.Operand(YRegisterTag, 1),
                0,
                YRegisterTag
            );

            // rem succeeding proves an integer divisor. The original left
            // operand retains only a numeric proof until exact equality.
            owner.Op(IsLess, LabelTag, checkMarker);
            IntegerSlot(1);
            owner.EmitTypedRegister(2, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitConstant(initial, 0);
            JumpTo(join);

            Mark(checkMarker);
            owner.Op(ExactEqualTest, LabelTag, checkEqual);
            IntegerSlot(0);
            owner.LiteralOperand(marker);
            owner.Op(IsGreaterOrEqual, LabelTag, checkEqual);
            IntegerSlot(1);
            owner.LiteralOperand(new Integer(lower.Value + 1));
            ReloadOutgoingY(1, 0);
            JumpTo(join);

            Mark(checkEqual);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(2, NumberTypeBits, registerTag: YRegisterTag);
            IntegerSlot(1);
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([1, 3]);
            at = EmitBranchCall(build with { Module = bm }, at);
            at = EmitBranchCall(test with { Module = probe }, at);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                0,
                ok,
                2
            );
            owner.EmitArithmeticLine(redo.SourceLine, ref at);
            EmitPayloadArithmetic(
                redo,
                0,
                0,
                () => IntegerSlot(2),
                () => owner.LiteralOperand(increment),
                0
            );
            JumpTo(join);

            Mark(unchanged);
            ReloadOutgoingY(0, 0);
            Mark(join);
            owner.Op(ExactNotEqualTest, LabelTag, finish);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(stop);
            EmitSavedRecordField(6, sentinel, 1);
            owner.Op(ExactEqualTest, LabelTag, advance);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.Operand(XRegisterTag, 1);
            Mark(finish);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 6);
            owner.LiteralOperand(end.Value);
            owner.EmitFrameReturn(7);

            Mark(advance);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(4, 3);
            ReloadOutgoingY(5, 1);
            ReloadOutgoingY(6, 0);
            EmitPreparedFrameTail(new(
                tail,
                tm,
                [],
                []
            ), at, 7);

            Mark(miss);
            owner.EmitFrameReturn(7);
            Mark(invalid);
            owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            void IntegerSlot(int slot) => owner.EmitTypedRegister(slot, IntegerTypeBits, registerTag: YRegisterTag);

            static bool SameSum(Expr.Binary binary, string sourceName, Integer step) =>
                binary is
                {
                    Operator: ErlangOperators.Plus,
                    Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer delta }
                } && variable.Name == sourceName && delta.Value == step.Value;
        }
    }
}
