using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CountedListFold(
            Expr.Call Validate,
            Expr.Match Valid,
            Integer RequiredAt,
            Expr.Match Required,
            Term Expected,
            Integer RejectAt,
            Expr.Call Reject,
            Term Reason,
            Expr.Call Read,
            Expr.Match Bound,
            Integer Minimum,
            Expr.Binary Increment,
            Integer Step,
            Expr.Call Repeat,
            long Start
        );

        private CountedListFold? ReadCountedListFold(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 3)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable last], Tail: null },
                        Erlang.Pattern.Variable size, Erlang.Pattern.Variable result],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Value: Expr.Call validate
                        } valid,
                        Expr.Match
                        {
                            Pattern: var discard, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable first, Right: Expr.Literal { Value: Integer requiredAt }
                                    },
                                    Body: Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Literal element], Tail: null },
                                        Value: Expr.Variable saved
                                    } required
                                },
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable second, Right: Expr.Literal { Value: Integer rejectAt }
                                    },
                                    Body: Expr.Call { Arguments: [Expr.Literal reason] } reject
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }
                        ]
                            }
                        }, Expr.Variable returned
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable count, Erlang.Pattern.Variable prior],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable field, Value: Expr.Call read },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable checkedValue,
                                Right: Expr.Literal { Value: Integer minimum }
                            }
                        } bound,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable remaining, Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable counter, Right: Expr.Literal { Value: Integer step }
                            } increment,
                            Expr.List { Items: [Expr.Variable added], Tail: Expr.Variable previous }]
                        } repeat
                    ]
                    }
                }]
                || !DistinctBindings(last, size, result) || !DistinctBindings(
                    head,
                    tail,
                    count,
                    prior,
                    field
                )
                || !IsWildcard(discard) || first.Name != size.Name || second.Name != size.Name
                || returned.Name != result.Name || saved.Name != result.Name || requiredAt.Value >= rejectAt.Value
                || !MatchesVariables(validate.Arguments, last) || !TryResolveOrdinaryCallTarget(validate, out _)
                || reject.Function is not (AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit)
                || !owner.ResolvesErlangBif(reject) || reject.DynamicRemote
                || !MatchesVariables(read.Arguments, head) || !TryResolveOrdinaryCallTarget(read, out _)
                || field.Name != added.Name || field.Name != checkedValue.Name || remaining.Name != tail.Name
                || counter.Name != count.Name || previous.Name != prior.Name || repeat.Function != function.Name
                || step.Value <= 0)
            {
                return null;
            }

            long? start = null;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (_, call) =>
            {
                if (ReferenceEquals(call, repeat))
                {
                    return true;
                }

                if (call.Arguments is not [_, Expr.Literal { Value: Integer seed }, var empty]
                    || !TryFoldSourceConstant(empty, out var initial) || initial is not Nil
                    || TermOrderLowerBound(seed) is not { } lower)
                {
                    return false;
                }

                start = Math.Min(start ?? lower, lower);

                return true;
            }
            ) || !start.HasValue)
            {
                return null;
            }

            return new(
                validate,
                valid,
                requiredAt,
                required,
                new Cons(element.Value, Nil.Value),
                rejectAt,
                reject,
                reason.Value,
                read,
                bound,
                minimum,
                increment,
                step,
                repeat,
                start.Value
            );
        }

        private bool TryEmitCountedListFold(FunctionDefinition function, int failure)
        {
            if (ReadCountedListFold(function) is not { } plan)
            {
                return false;
            }

            int stop = Label();
            int expected = Label();
            int done = Label();
            int more = Label();
            int badList = Label();
            int badFlag = Label();
            int badValue = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, more);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(plan.Validate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, badFlag);
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower: plan.Start,
                registerTag: YRegisterTag
            );
            owner.Operand(LabelTag, done);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(plan.RequiredAt);
            owner.Operand(LabelTag, expected);
            owner.LiteralOperand(plan.RejectAt);
            owner.Operand(LabelTag, stop);
            Mark(stop);
            owner.EmitConstant(plan.Reason, 0);
            EmitBranchTail(plan.Reject, 2, at);
            Mark(expected);
            owner.Op(ExactEqualTest, LabelTag, badList);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(plan.Expected);
            Mark(done);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            Mark(more);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(plan.Read, location);
            owner.Op(IsGreaterOrEqual, LabelTag, badValue);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Minimum);
            owner.EmitArithmeticLine(plan.Increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Increment.Operator, 2));
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                lower: plan.Start,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(plan.Step);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(plan.Repeat, 3, at);

            Mark(badList);
            owner.EmitLine(new BeamSourceLocation(plan.Required.PreprocessorFile ?? location.File, plan.Required.SourceLine));
            owner.Op(BadMatch, YRegisterTag, 0);
            Mark(badFlag);
            owner.EmitLine(new BeamSourceLocation(plan.Valid.PreprocessorFile ?? location.File, plan.Valid.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitFalseMatch(badValue, plan.Bound);

            return true;
        }
    }
}
