using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProductPipeline(
            Expr.Call? Prepare,
            Expr.Match Match,
            Expr.Call Checked,
            Expr.Call Split,
            Expr.Call Finish,
            Term? First,
            Term? Second
        );

        private ProductPipeline? ReadProductPipeline(Clause row, Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: var columns, Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable cursor,
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                            }, Value: Expr.Call check
                        } match,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable next,
                        Erlang.Pattern.Variable c]
                            }, Value: Expr.Call split
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable d, Value: Expr.Call finish },
                    Expr.Tuple { Items: [Expr.Variable key, var first, var second, _, _, _, _] } output]
                    } sequence
                }
                || columns.Count is not (1 or 2) || columns[^1] is not Erlang.Pattern.Variable field || mode.Name != key.Name
                || !DistinctBindings(
                    input,
                    mode,
                    field,
                    cursor,
                    a,
                    b,
                    next,
                    c,
                    d
                )
                || !MatchesVariables(check.Arguments, field, mode) || !MatchesVariables(split.Arguments, cursor)
                || !MatchesVariables(finish.Arguments, next) || !MatchesVariables(
                    output.Items.Skip(3).ToArray(),
                    a,
                    b,
                    c,
                    d
                )
                || !HasOrdinaryClosedTryTarget(check) || !HasOrdinaryClosedTryTarget(split) || !BindColumnCall(ref finish)
                || !HasFixedTupleCallResult(split, 2) || !EveryLocalExit(check, value =>
                    value is Expr.Tuple { Items.Count: >= 2 } or Expr.Literal { Value: TupleTerm { Items.Count: >= 2 } }))
            {
                return null;
            }

            if (columns.Count == 1 && sequence.Items.Count == 4 && TryFoldSourceConstant(first, out var x)
                && TryFoldSourceConstant(second, out var y))
            {
                return new ProductPipeline(
                    null,
                    match,
                    check,
                    split,
                    finish,
                    x,
                    y
                );
            }

            if (columns is not [Erlang.Pattern.Variable extra, _] || sequence.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                    Value: Expr.Call prepare
                }, _, _, _, _]
                || !DistinctBindings(
                    input,
                    mode,
                    field,
                    cursor,
                    a,
                    b,
                    next,
                    c,
                    d,
                    extra,
                    left,
                    right
                )
                || !MatchesVariables(prepare.Arguments, extra) || !MatchesVariables([first, second], left, right)
                || !HasOrdinaryClosedTryTarget(prepare) || !HasFixedTupleCallResult(prepare, 2))
            {
                return null;
            }

            return new ProductPipeline(
                prepare,
                match,
                check,
                split,
                finish,
                null,
                null
            );
        }

        // The second column is live across the optional first call.
        // Its slot becomes the returned pair, then the checked tuple and
        // the final field occupy the next available slots in either arm.
        private bool TryEmitProductPipeline(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, ..] } select,
                        Clauses: [var longer, var shorter]
                    } choice
                }]
                || !DistinctBindings(input, mode) || source.Name != input.Name || !BindColumnCall(ref select)
                || !ReadSplitConstants(select, out var constants)
                || ReadProductPipeline(longer, input, mode) is not { Prepare: { } prepare } pair
                || ReadProductPipeline(shorter, input, mode) is not { Prepare: null } single)
            {
                return false;
            }

            int one = Label();
            int badPair = Label();
            int badSingle = Label();
            int miss = Label();
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            owner.EmitIndependentCallMoves(constants);
            var at = EmitBranchCall(select, location);
            EmitProjectList(
                0,
                1,
                2,
                miss
            );
            owner.EmitNonemptyList(2, one);
            owner.EmitListParts(
                2,
                YRegisterTag,
                2,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, miss);
            owner.MoveToX0(XRegisterTag, 1);
            var next = EmitBranchCall(prepare, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitArm(
                pair,
                next,
                1,
                badPair
            );
            Mark(one);
            owner.EmitNilTest(XRegisterTag, 2, miss);
            owner.MoveToX0(XRegisterTag, 1);
            EmitArm(
                single,
                at,
                2,
                badSingle
            );

            EmitBinaryDetailBadMatch(badPair, pair.Match, pair.Checked);
            EmitBinaryDetailBadMatch(badSingle, single.Match, single.Checked);
            EmitBinaryCaseFailure(choice, miss, 0);

            return true;

            void EmitArm(
                ProductPipeline pipeline,
                BeamSourceLocation previous,
                int slot,
                int fail
            )
            {
                ReloadOutgoingY(3, 1);
                var position = EmitBranchCall(pipeline.Checked, previous);
                EmitUnaryGuardInstruction(AutoImportNames.TupleSize, 0);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, slot);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    2,
                    MaxTupleArity
                );
                owner.Operand(BeamWire.IntegerTag, 3);
                owner.EmitTuplePart(0, 0, 0);
                position = EmitBranchCall(pipeline.Split, position);
                owner.EmitTuplePart(0, 0, 1);
                ProjectResultSlot(1, slot - 1);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(pipeline.Finish, position);
                EmitOwnedRecordHeap(8, 1);
                owner.EmitTuplePart(
                    slot,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    slot,
                    2,
                    2,
                    YRegisterTag
                );
                if (pipeline.Prepare != null)
                {
                    owner.EmitTuplePart(
                        2,
                        0,
                        3,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        2,
                        1,
                        4,
                        YRegisterTag
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 7);
                owner.Operand(YRegisterTag, 3);
                if (pipeline.Prepare != null)
                {
                    owner.Operand(XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 4);
                }
                else
                {
                    owner.LiteralOperand(pipeline.First!);
                    owner.LiteralOperand(pipeline.Second!);
                }

                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, slot - 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(4);
            }
        }
    }
}
