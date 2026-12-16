using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RejectedValues(
            Expr.Call Call,
            Term Target,
            Term Message,
            int[] Inputs,
            Term Result
        );

        private RejectedValues? ReadRejectedValues(Expr expression, params Erlang.Pattern.Variable[] arguments)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                Expr.Call
                    {
                        Arguments: [Expr.Literal target, Expr.Literal message,
                    Expr.List { Tail: null, Items.Count: > 0 } values]
                    } report, Expr.Literal result]
                }
                || !TryResolveOrdinaryCallTarget(report, out _) || values.Items.Count > FirstReservedXRegister)
            {
                return null;
            }

            var inputs = values.Items.Select(value => Array.FindIndex(arguments, v => v.Name == (value as Expr.Variable)?.Name)).ToArray();

            return inputs.Contains(-1) ? null : new(
                report,
                target.Value,
                message.Value,
                inputs,
                result.Value
            );
        }

        private sealed record MemberResult(
            Expr.Call Source,
            Expr.Call Test,
            Term Tag,
            RejectedValues Failure
        );

        private MemberResult? ReadMemberResult(Expr expression, params Erlang.Pattern.Variable[] arguments)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module,
                        DynamicRemote: false, Function: ListModuleNames.Member, Arguments: [Expr.Variable value,
                    Expr.Call { Arguments: [] } produce]
                    } test
                } decision || value.Name != arguments[^1].Name
                || !TryResolveOrdinaryCallTarget(produce, out _) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable item] } || item.Name != value.Name
                || ReadRejectedValues(no, arguments) is not { } reject)
            {
                return null;
            }

            return new(
                produce,
                test,
                tag.Value,
                reject
            );
        }

        private bool TryEmitCheckedMembership(FunctionDefinition function)
        {
            if (recursiveClosure is not (null or { SelfName: null, GuardFailure: null, CaptureCount: 0 })
                || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable value], Guard: { } guard,
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable seen, var empty]
                                },
                                Value: Expr.Call { Arguments: [Expr.Variable original, Expr.Literal mode] } check
                            } match,
                            var accepted]
                        }, Catches: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }], Body: var handler }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable other], Body: var special },
                { Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: var fallback }]
                || !DistinctBindings(input, value) || !DistinctBindings(a, b) || IsWildcard(other)
                || FoldConjuncts(guard).ToArray() is not [var first, var second]
                || !IsUnaryBif(first, AutoImportNames.IsList, input) || !IsUnaryBif(second, AutoImportNames.IsAtom, value)
                || original.Name != input.Name || seen.Name != input.Name || !IsEmptyListPattern(empty)
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(stack)
                || !TryResolveOrdinaryCallTarget(check, out _) || !HasTupleResult([check], null)
                || ReadMemberResult(accepted, input, value) is not { } inside
                || ReadRejectedValues(handler, input, value) is not { } caught
                || ReadMemberResult(special, other) is not { } alternate
                || ReadRejectedValues(fallback, a, b) is not { } reject
                || reject.Inputs is not [0, 1])
            {
                return false;
            }

            int negative = Label();
            int end = Label();
            int recover = Label();
            int next = Label();
            int missing = Label();
            int last = Label();
            int invalid = Label();
            EmitProjectionTest(IsList, 0, next);
            EmitProjectionTest(IsAtom, 1, next);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, recover);
            owner.EmitConstant(mode.Value, 1);
            var at = EmitBranchCall(check, location);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 2, 1);
            EmitProjectionTest(IsNil, 1, invalid);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            at = Select(
                inside,
                1,
                negative,
                at
            );
            JumpTo(end);
            Mark(negative);
            Report(
                inside.Failure,
                3,
                at,
                true
            );
            Mark(end);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(recover);
            owner.Op(TryCase, YRegisterTag, 2);
            Report(
                caught,
                3,
                location,
                false
            );
            Mark(next);
            owner.EmitAtomTest(0, marker.Name, last);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            at = Select(
                alternate,
                0,
                missing,
                location
            );
            owner.EmitFrameReturn(1);
            Mark(missing);
            Report(
                alternate.Failure,
                1,
                at,
                false
            );
            Mark(last);
            Report(
                reject,
                0,
                location,
                false
            );
            EmitBinaryDetailBadMatch(invalid, match, check);

            return true;

            BeamSourceLocation Select(
                MemberResult row,
                int slot,
                int fail,
                BeamSourceLocation previous
            )
            {
                var line = EmitBranchCall(row.Source, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(slot, 0);
                line = EmitBranchCall(row.Test, line);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, fail);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(row.Tag);
                owner.Operand(YRegisterTag, slot);

                return line;
            }

            void Report(
                RejectedValues plan,
                int slots,
                BeamSourceLocation previous,
                bool inTry
            )
            {
                int words = ConsHeapWords * plan.Inputs.Length;
                if (slots == 0)
                {
                    EmitFrameAllocation(2, 0, words);
                }
                else
                {
                    EmitOwnedRecordHeap(words, 0);
                }

                int temp = slots == 0 ? 1 : 0;
                int? tail = null;
                foreach (int i in Enumerable.Range(0, plan.Inputs.Length).Reverse())
                {
                    EmitBranchCons(() => owner.Operand(slots == 0 ? XRegisterTag : YRegisterTag, plan.Inputs[i]), tail, i == 0 ? 2 : temp);
                    tail = temp;
                }

                owner.EmitConstant(plan.Message, 1);
                if (!inTry && slots != 0)
                {
                    EmitRangeTrim(slots, 0);
                }

                owner.EmitConstant(plan.Target, 0);
                EmitBranchCall(plan.Call, previous);
                owner.EmitConstant(plan.Result, 0);
                if (!inTry)
                {
                    owner.EmitFrameReturn(0);
                }
            }
        }
    }
}
