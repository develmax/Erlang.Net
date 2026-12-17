using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep only the projected pair and the second parameter across
        // calls. The right-hand consumer runs after the left result has
        // replaced the final expired input on the frame.
        private bool TryEmitSplitTupleConsumers(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call { Arguments.Count: 1 } split
                        } read, ..]
                    } body
                }]
                || !DistinctBindings(
                    input,
                    context,
                    left,
                    right
                ) || !Resolve(ref split))
            {
                return false;
            }

            if (body.Items is [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable amount,
                    Value: Expr.Call { Arguments: [var basis, Expr.Variable measured] } measure
                }, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable adjusted,
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable prior, Right: Expr.Variable delta
                    } add
                }, Expr.Match { Pattern: Erlang.Pattern.Variable suffix, Value: Expr.Call convert },
                Expr.Tuple { Items: [Expr.Call first, Expr.Call second] }]
                && MatchesVariables(split.Arguments, input) && TryFoldSourceConstant(basis, out var literal)
                && DistinctBindings(
                    input,
                    context,
                    left,
                    right,
                    amount,
                    adjusted,
                    suffix
                )
                && measured.Name == left.Name && prior.Name == context.Name && delta.Name == amount.Name
                && MatchesVariables(convert.Arguments, right) && MatchesVariables(first.Arguments, left, context)
                && MatchesVariables(second.Arguments, suffix, adjusted)
                && Resolve(ref measure) && Resolve(ref convert) && Resolve(ref first) && Resolve(ref second))
            {
                int invalid = Label();
                EmitFrameAllocation(2, 4);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(1, 3);
                var at = EmitBranchCall(split, location);
                owner.EmitTupleCheck(0, 2, invalid);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    0,
                    2
                );
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    1
                );
                ReloadOutgoingY(2, 1);
                owner.EmitConstant(literal, 0);
                at = EmitBranchCall(measure, at);
                owner.EmitArithmeticLine(add.SourceLine, ref at);
                EmitCheckedArithmetic(add.Operator, 1);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
                at = EmitBranchCall(convert, at);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 2);
                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(first, at);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(0, 1);
                EmitRangeTrim(1, 1);
                Complete(second, at, invalid);

                return true;
            }

            if (split.Arguments is [Expr.Call prepare] && MatchesVariables(prepare.Arguments, input)
                && body.Items is [_, Expr.Case
                {
                    Value: Expr.Call project, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }],
                        Body: Expr.Call { Arguments: [var message, Expr.Variable carried] } stop
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable name], Body: Expr.Sequence
                        {
                            Items: [
                                  Expr.Match { Pattern: Erlang.Pattern.Variable piece, Value: Expr.Call strip },
                                  Expr.Tuple { Items: [Expr.Call transform, Expr.Call consume] }]
                        }
                    }]
                }]
                && DistinctBindings(
                    input,
                    context,
                    left,
                    right,
                    name,
                    piece
                )
                && MatchesVariables(project.Arguments, left) && TryFoldSourceConstant(message, out var code)
                && carried.Name == context.Name && MatchesVariables(strip.Arguments, right)
                && MatchesVariables(transform.Arguments, name) && MatchesVariables(consume.Arguments, piece, context)
                && Resolve(ref prepare) && Resolve(ref project) && HasOrdinaryClosedTryTarget(stop)
                && Resolve(ref strip) && Resolve(ref transform) && Resolve(ref consume))
            {
                int nonempty = Label();
                int invalid = Label();
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 2);
                var at = EmitBranchCall(prepare, location);
                at = EmitBranchCall(split, at);
                owner.EmitTupleCheck(0, 2, invalid);
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    1
                );
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(project, at);
                SaveOutgoingX(0, 0);
                owner.EmitNilTest(XRegisterTag, 0, nonempty);
                ReloadOutgoingY(2, 1);
                owner.EmitConstant(code, 0);
                EmitProtectedProjectionTail(stop, 3, at);
                Mark(nonempty);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1]);
                at = EmitBranchCall(strip, at);
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 2);
                at = EmitBranchCall(transform, at);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                EmitRangeTrim(1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                Complete(consume, at, invalid);

                return true;
            }

            return false;

            bool Resolve(ref Expr.Call call) =>
                BindActionCall(ref call) && (call.Module is not null || HasOrdinaryClosedTryTarget(call));

            void Complete(Expr.Call call, BeamSourceLocation previous, int failure)
            {
                EmitBranchCall(call, previous);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                EmitColumnMatchFailure(
                    failure,
                    read,
                    XRegisterTag,
                    0
                );
            }
        }
    }
}
