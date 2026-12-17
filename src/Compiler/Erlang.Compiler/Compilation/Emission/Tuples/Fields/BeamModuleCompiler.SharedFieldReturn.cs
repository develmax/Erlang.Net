using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedFieldReturn(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts())
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitSharedFieldFallback(function),
                3 => TryEmitSharedContinuation(function),
                4 => TryEmitSharedComparison(function),
                _ => false
            };
        }

        private bool TryEmitSharedFieldFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable record], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.RecordAccess data] } first, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple status], Body: var initial },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal next, Expr.RecordAccess field] } second, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.Case
                                    {
                                        Value: Expr.Call check, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal pass], Body: var unchanged },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Variable added], Body: Expr.Tuple
                                            {
                                                Items: [
                                            Expr.Literal { Value: Atom reply }, Expr.List
                                                {
                                                    Items: [Expr.Variable head],
                                                    Tail: Expr.RecordAccess tail
                                                }]
                                            }
                                        }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var other }]
                            }
                        }]
                    } choice
                }]
                || !ReadsField(data, record) || !SameField(data, field) || !SameField(data, tail)
                || !HasDiscardedTupleFields(status, record.Name) || !DistinctBindings(record, added)
                || !IndependentVariables([ignored], record) || added.Name != head.Name || !MatchesVariables(check.Arguments, record)
                || !IsRecordReply(initial, reply, data) || !IsRecordReply(unchanged, reply, data) || !IsRecordReply(other, reply, data)
                || new[] { first, second, check }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int nextTest = Label();
            int keep = Label();
            int fail = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                Term.A(data.Name),
                data.Arity
            );
            EmitBranchFrame(1, 0);
            owner.EmitTuplePart(0, data.Index, 1);
            owner.EmitConstant(key.Value, 0);
            var previous = EmitBranchCall(first, location);
            owner.Op(IsTuple, LabelTag, nextTest);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, fail);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, status.Items.Count);
            Reply(false);
            Mark(nextTest);
            owner.EmitAtomTest(0, missing.Name, fail);
            owner.EmitTuplePart(
                0,
                data.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(next.Value, 0);
            var at = EmitBranchCall(second, previous);
            EmitDecisionIndicator(0, marker.Value, keep);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(check, at);
            EmitInferredTest(
                check,
                pass.Value,
                keep,
                negate: true
            );
            Reply(true);
            Mark(keep);
            Reply(false);
            Mark(fail);
            EmitCaseEnd(CaseSourceLocation(choice));
            Mark(invalid);
            owner.EmitArithmeticLine(data.SourceLine, ref previous);
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;

            void Reply(bool append)
            {
                EmitOwnedRecordHeap(3 + (append ? ConsHeapWords : 0), append ? 1 : 0);
                owner.EmitTuplePart(
                    0,
                    data.Index,
                    append ? 1 : 0,
                    YRegisterTag
                );
                if (append)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                }
                EmitLookupTag(reply, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private void EmitTwoWaySelection(
            int types,
            int miss,
            Atom first,
            int firstLabel,
            Atom second,
            int secondLabel
        )
        {
            owner.instructions.WriteByte(SelectValue);
            if (types != 0)
            {
                owner.EmitTypedRegister(0, types);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(LabelTag, miss);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(first);
            owner.Operand(LabelTag, firstLabel);
            owner.LiteralOperand(second);
            owner.Operand(LabelTag, secondLabel);
        }

        private bool TryEmitSharedContinuation(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Case
                    {
                        Value: Expr.Call start, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal fallback], Body: Expr.Case
                            {
                                Value: Expr.Call next, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom unknown }], Body: Expr.Case
                                    {
                                        Value: Expr.Call last, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal pass], Body: Expr.Literal returned },
                                        { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Call tail }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom keep }], Body: Expr.Literal preserved },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable payload], Body: Expr.Call finish }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable body], Body: Expr.Variable same }]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    value
                ) || !DistinctBindings(
                    a,
                    b,
                    c,
                    payload
                ) || !DistinctBindings(
                    a,
                    b,
                    c,
                    body
                )
                || !pass.Value.Equals(returned.Value) || !keep.Equals(preserved.Value) || keep.Equals(unknown)
                || body.Name != same.Name || !MatchesVariables(tail.Arguments, value, c) || !MatchesVariables(finish.Arguments, payload, c)
                || tail.Function != finish.Function || tail.Module is not null || finish.Module is not null
                || tail.DynamicRemote || finish.DynamicRemote || !entries.TryGetValue((tail.Function, 2), out int entry)
                || new[] { start, next, last }.Any(call => !MatchesVariables(
                    call.Arguments,
                    a,
                    b,
                    c
                )
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int retry = Label();
            int complete = Label();
            int done = Label();
            EmitBranchFrame(3, 0);
            var at = EmitBranchCall(start, location);
            EmitInferredTest(start, fallback.Value, done);
            Restore(false);
            at = EmitBranchCall(next, at);
            EmitTwoWaySelection(
                ReadCallResultUnion(next),
                complete,
                keep,
                done,
                unknown,
                retry
            );
            Mark(retry);
            Restore(true);
            EmitBranchCall(last, at);
            EmitInferredTest(
                last,
                pass.Value,
                done,
                negate: true
            );
            Mark(complete);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, 3);
            Mark(done);
            owner.EmitFrameReturn(3);

            return true;

            void Restore(bool final)
            {
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                if (final)
                {
                    owner.EmitSlotKills([1, 2]);
                }
            }
        }

        private bool TryEmitSharedComparison(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable info, Erlang.Pattern.Variable data, Erlang.Pattern.Variable value],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Call strip] } convert, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal match], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable read, Value: Expr.Call make },
                            Expr.Case
                                {
                                    Value: Expr.Variable source, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: var accepted },
                                    { Guard: null, Patterns: [var any], Body: var rejected }]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Case
                            {
                                Value: Expr.Call
                                { Arguments: [Expr.Variable key, Expr.RecordAccess field, Expr.Literal option] } check, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal bad], Body: var fail },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var ok }]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(
                    info,
                    data,
                    value,
                    read
                ) || !IndependentVariables(
                    [unused, ignored, other],
                    info,
                    data,
                    value,
                    read
                )
                || !MatchesVariables(strip.Arguments, value) || !MatchesVariables(make.Arguments, data)
                || source.Name != read.Name || same.Name != value.Name || !IsWildcard(any) || key.Name != info.Name || !ReadsField(field, data)
                || !AttributeLiteral.TryNormalizeConstant(accepted, out var result) || !AttributeLiteral.TryNormalizeConstant(ok, out var alt)
                || !result.Equals(alt) || !AttributeLiteral.TryNormalizeConstant(rejected, out var miss)
                || !AttributeLiteral.TryNormalizeConstant(fail, out var denied) || !miss.Equals(denied)
                || new[] { strip, convert, make, check }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int compare = Label();
            int failed = Label();
            int done = Label();
            int invalid = Label();
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(strip, location);
            at = EmitBranchCall(convert, at);
            EmitDecisionIndicator(0, match.Value, compare);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1, 2]);
            EmitBranchCall(make, at);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            JumpTo(done);
            Mark(compare);
            owner.EmitRecordTest(
                invalid,
                YRegisterTag,
                1,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(
                1,
                field.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(option.Value, 2);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([0, 1, 2]);
            var previous = EmitBranchCall(check, at);
            EmitInferredTest(check, bad.Value, done);
            Mark(failed);
            owner.EmitConstant(miss, 0);
            owner.EmitFrameReturn(3);
            Mark(done);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            owner.EmitArithmeticLine(field.SourceLine, ref previous);
            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
