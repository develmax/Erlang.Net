using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool ReadsField(Expr.RecordAccess access, Erlang.Pattern.Variable record) =>
            access.Value is Expr.Variable input && input.Name == record.Name && access.Index > 0 && access.Index < access.Arity;

        private bool HasCheckedFieldPath(FunctionDefinition function, int parameter, Expr.RecordAccess access)
        {
            if (!CanUseEntryTypeFacts())
            {
                return false;
            }

            var active = new HashSet<(string Name, int Arity, int Parameter)>();

            return Known(function, parameter);

            bool Known(FunctionDefinition target, int input)
            {
                var key = (target.Name, target.Arity, input);
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add(key))
                {
                    return false;
                }

                bool known = HasProvenRecordInput(
                    target,
                    input,
                    access.Name,
                    access.Arity
                )
                    || HasOnlyLocalCalls(
                        target,
                        target.Arity,
                        (caller, use) =>
                    {
                        if (use.Arguments[input] is not Expr.Variable value || caller.Clauses is not [{ Guard: null } row]
                            || !HasUnconditionalParameters(row) || !IndependentVariables(row.Patterns))
                        {
                            return false;
                        }

                        int index = Array.FindIndex(row.Patterns.ToArray(), p => p is Erlang.Pattern.Variable variable && variable.Name == value.Name);
                        if (index < 0)
                        {
                            return false;
                        }

                        bool checkedHere = false;

                        return Reaches(row.Body, ref checkedHere) && (checkedHere || Known(caller, index));

                        bool Reaches(Expr expr, ref bool proven)
                        {
                            if (ReferenceEquals(expr, use))
                            {
                                return true;
                            }
                            if (expr is Expr.Sequence sequence)
                            {
                                foreach (Expr item in sequence.Items)
                                {
                                    if (Reaches(item, ref proven))
                                    {
                                        return true;
                                    }
                                }
                            }
                            else if (expr is Expr.Match match)
                            {
                                return Reaches(match.Value, ref proven);
                            }
                            else if (expr is Expr.Case choice)
                            {
                                if (Reaches(choice.Value, ref proven))
                                {
                                    return true;
                                }
                                foreach (var arm in choice.Clauses)
                                {
                                    bool path = proven;
                                    if (Reaches(arm.Body, ref path))
                                    {
                                        proven = path;

                                        return true;
                                    }
                                }
                            }
                            else if (expr is Expr.Call { DynamicRemote: false } call)
                            {
                                proven |= call.Arguments.Any(arg => arg is Expr.RecordAccess
                                { Value: Expr.Variable tested } read && tested.Name == value.Name
                                    && read.Name == access.Name && read.Arity == access.Arity);
                            }

                            return false;
                        }
                    }
                    );

                active.Remove(key);

                return known;
            }
        }

        private void EmitInferredTest(
            Expr.Call call,
            Term key,
            int failure,
            bool negate = false
        )
        {
            owner.Op(negate ? ExactNotEqualTest : ExactEqualTest, LabelTag, failure);
            int type = ReadCallResultUnion(call);
            if (type == 0)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, type);
            }

            owner.LiteralOperand(key);
        }

        private bool TryEmitCheckedFieldChoices(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts())
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitFieldProbe(function) || TryEmitPrefixBoundary(function, failure),
                3 => TryEmitRepeatedFieldRead(function) || TryEmitFieldComparison(function),
                4 => TryEmitFieldComparison(function),
                _ => false
            };
        }

        private bool TryEmitFieldProbe(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable record],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key, Value: Expr.Call
                            { Arguments: [Expr.RecordAccess first, ..] } read
                        },
                        Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable payload] }],
                                Body: Expr.Call tail
                            },
                            { Guard: null, Patterns: [var any], Body: var missing }]
                        }]
                    }
                }]
                || !DistinctBindings(record, key, payload) || !IsWildcard(any) || !AttributeLiteral.TryNormalizeConstant(missing, out var result)
                || !MatchesVariables(lookup.Arguments, key) || !MatchesVariables(
                    tail.Arguments,
                    key,
                    record,
                    payload
                )
                || read.Arguments.Any(arg => arg is not Expr.RecordAccess field || !ReadsField(field, record)
                    || field.Name != first.Name || field.Arity != first.Arity)
                || !HasCheckedFieldPath(function, 0, first) || new[] { read, lookup, tail }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int miss = Label();
            EmitBranchFrame(1, 1);
            for (int i = 0; i < read.Arguments.Count; i++)
            {
                owner.EmitTuplePart(
                    i == 0 ? 0 : 1,
                    ((Expr.RecordAccess)read.Arguments[i]).Index,
                    i,
                    i == 0 ? XRegisterTag : YRegisterTag
                );
            }
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(lookup, at);
            owner.EmitCatchTagTest(0, ok.Name, miss);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(tail, 2, at);
            Mark(miss);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitPrefixBoundary(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Literal same },
                { Guard: null, Patterns: [var empty], Body: var result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal first, Erlang.Pattern.Literal second], Tail: { } ignore }],
                    Body: var stop
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Variable item], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }]
                || !marker.Equals(same.Value) || !IsEmptyListPattern(empty) || !IsNilExpression(result) || !IsNilExpression(stop)
                || !IsWildcard(ignore) || !DistinctBindings(head, tail) || head.Name != item.Name
                || !MatchesVariables(recur.Arguments, tail) || recur.Function != function.Name
                || !TryResolveOrdinaryCallTarget(recur, out _))
            {
                return false;
            }

            int copy = Label();
            int baseCase = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, baseCase);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitDecisionIndicator(1, first.Value, copy);
            owner.EmitNonemptyList(0, copy);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitDecisionIndicator(2, second.Value, copy);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(copy);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(baseCase);
            owner.Op(IsAtom, LabelTag, nil);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(marker);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitRepeatedFieldRead(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable record, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal a, Expr.RecordAccess field] } first, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.Literal result },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal b, Expr.RecordAccess next] } second, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal other], Body: Expr.Literal same },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Call tail }]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    record,
                    input,
                    value
                ) || !IndependentVariables(
                    [ignored],
                    key,
                    record,
                    input,
                    value
                )
                || !marker.Value.Equals(result.Value) || !other.Value.Equals(same.Value)
                || !ReadsField(field, record) || !SameField(field, next) || !HasCheckedFieldPath(function, 1, field)
                || !MatchesVariables(
                    tail.Arguments,
                    key,
                    record,
                    input,
                    value
                )
                || new[] { first, second, tail }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int done = Label();
            int found = Label();
            EmitBranchFrame(3, 0);
            owner.EmitTuplePart(1, field.Index, 1);
            owner.EmitConstant(a.Value, 0);
            var at = EmitBranchCall(first, location);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            owner.EmitTuplePart(
                1,
                field.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(b.Value, 0);
            at = EmitBranchCall(second, at);
            EmitDecisionIndicator(0, other.Value, found);
            Mark(done);
            owner.EmitFrameReturn(3);
            Mark(found);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(2, 0);
            EmitBranchTail(tail, 3, at);

            return true;
        }

        private bool TryEmitFieldComparison(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: var args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Call { Arguments: [Expr.Variable key, Expr.RecordAccess field] } fetch]
                        } normalize,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Literal same },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Case
                            { Value: Expr.Call test, Clauses: [var success, var alternate] }
                        }]
                    }
                }]
                || !IndependentVariables(args, result) || !missing.Value.Equals(same.Value)
                || args[0] is not Erlang.Pattern.Variable record || args[2] is not Erlang.Pattern.Variable selector
                || args[function.Arity == 3 ? 1 : 3] is not Erlang.Pattern.Variable retained
                || !DistinctBindings(
                    record,
                    selector,
                    retained,
                    result
                ) || key.Name != selector.Name || !ReadsField(field, record)
                || !HasCheckedFieldPath(function, 0, field)
                || new[] { fetch, normalize, test }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            if (function.Arity == 4 && test is
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Member,
                    Arguments: [Expr.Literal needle, Expr.Variable list]
                } && list.Name == result.Name
                && success is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal accepted }
                && alternate is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Call tail }
                && MatchesVariables(tail.Arguments, retained, result) && TryResolveOrdinaryCallTarget(tail, out _))
            {
                var at = Read();
                int miss = Label();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(needle.Value, 0);
                at = EmitBranchCall(test, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
                owner.EmitConstant(accepted.Value, 0);
                owner.EmitFrameReturn(2);
                Mark(miss);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                EmitBranchTail(tail, 2, at);

                return true;
            }

            if (function.Arity != 3 || !MatchesVariables(test.Arguments, result)
                || success is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }],
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable original] }
                }
                || original.Name != result.Name || alternate is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable converted],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call prepare },
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call convertLeft },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call convertRight },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable a, Right: Expr.Variable b },
                                Body: Expr.Literal low
                            },
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable c, Right: Expr.Variable d },
                                Body: Expr.Literal high
                            }]
                        } condition]
                    }
                }
                || !DistinctBindings(
                    record,
                    selector,
                    retained,
                    result,
                    converted,
                    prepared,
                    left,
                    right
                )
                || a.Name != left.Name || b.Name != right.Name || c.Name != left.Name || d.Name != right.Name
                || !MatchesVariables(prepare.Arguments, converted) || !MatchesVariables(convertLeft.Arguments, retained)
                || !MatchesVariables(convertRight.Arguments, prepared)
                || new[] { prepare, convertLeft, convertRight }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var previous = Read();
            int compare = Label();
            int other = Label();
            int failed = Label();
            previous = EmitBranchCall(test, previous);
            owner.EmitAtomTest(0, marker.Name, compare);
            EmitSavedStateResult(tag.Value, 2, 0);
            Mark(compare);
            owner.EmitSlotKills([0]);
            previous = EmitBranchCall(prepare, previous);
            previous = ConvertValue(convertLeft, previous);
            ConvertValue(convertRight, previous);
            owner.Op(IsGreaterOrEqual, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(low.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(other);
            owner.Op(IsGreaterOrEqual, LabelTag, failed);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(high.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(failed);
            if (condition.SourceLine != 0)
            {
                owner.EmitLine(new(condition.PreprocessorFile ?? location.File, condition.SourceLine));
            }
            owner.instructions.WriteByte(IfEnd);

            return true;

            BeamSourceLocation Read()
            {
                int found = Label();
                EmitFrameAllocation(function.Arity, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(function.Arity == 3 ? 1 : 3, 1);
                owner.EmitTuplePart(0, field.Index, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(fetch, location);
                at = EmitBranchCall(normalize, at);
                SaveOutgoingX(0, 0);
                EmitInferredTest(normalize, missing.Value, found);
                owner.EmitFrameReturn(2);
                Mark(found);

                return at;
            }

            BeamSourceLocation ConvertValue(Expr.Call call, BeamSourceLocation at)
            {
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);

                return EmitBranchCall(call, at);
            }
        }
    }
}
