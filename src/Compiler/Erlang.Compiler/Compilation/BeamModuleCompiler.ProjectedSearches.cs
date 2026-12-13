using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedSearches(FunctionDefinition function, int fail)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitMergedAdjacent(function, fail) || TryEmitLocatedAppend(function),
                2 => TryEmitSavedPairLookup(function, fail) || TryEmitNestedKeyLookup(function, fail),
                3 => TryEmitBoundedPrefix(function, fail),
                _ => false
            };
        }

        private static bool IndependentVariables(IEnumerable<Pattern> patterns, params Erlang.Pattern.Variable[] prefix)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (Pattern pattern in prefix.Cast<Pattern>().Concat(patterns))
            {
                if (pattern is not Erlang.Pattern.Variable variable || !IsWildcard(variable) && !names.Add(variable.Name))
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryEmitMergedAdjacent(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var nil },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: null }],
                    Body: Expr.List { Items: [Expr.Variable same], Tail: null }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest }]
                    } repeat
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable next }],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable value], Tail: Expr.Call
                        { Module: null, DynamicRemote: false, Arguments: [Expr.Variable more] } recurse
                    }
                }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !DistinctBindings(a, tail) || !DistinctBindings(head, next)
                || IsWildcard(h) || h.Name != same.Name || a.Name != b.Name || first.Name != a.Name || rest.Name != tail.Name
                || value.Name != head.Name || next.Name != more.Name || repeat.Function != function.Name || recurse.Function != function.Name
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int single = Label();
            int keep = Label();
            int other = Label();
            int unchanged = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, single);
            owner.EmitListParts(
                2,
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            owner.Op(ExactEqualTest, LabelTag, keep);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
            Mark(single);
            // Only [] returns the original cons. An improper tail must
            // reach the recursive call, including its function_clause edge.
            owner.Op(ExactNotEqualTest, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(Nil.Value);
            Mark(keep);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(recurse, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(other);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            Mark(unchanged);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitLocatedAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Arguments: [Expr.Variable source, var one] } first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call { Arguments: [Expr.Variable x, var two] } second },
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable y] } read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom record }, ..] } tuple]
                                }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Binary
                                    { Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: Expr.Variable right } append]
                                } convert
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable reason] }],
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [Expr.Literal wrapper, Expr.Tuple
                                        { Items: [Expr.Variable original, Expr.Variable detail] }]
                                    }]
                                } raise
                            }]
                        } decision]
                    }
                }]
                || ok.Equals(failed) || !DistinctBindings(
                    input,
                    a,
                    b,
                    reason
                ) || input.Name != source.Name
                || x.Name != a.Name || y.Name != b.Name || original.Name != input.Name || detail.Name != reason.Name
                || !IndependentVariables(
                    tuple.Items.Skip(1),
                    input,
                    a,
                    b
                )
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(raise, out var external, true)
                || external is null || !entries.TryGetValue((convert.Function, 1), out int target)
                || !AttributeLiteral.TryNormalizeConstant(one, out Term initial) || !AttributeLiteral.TryNormalizeConstant(two, out Term suffix))
            {
                return false;
            }

            var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            int lhs = Array.IndexOf(fields, left.Name) + 1;
            int rhs = Array.IndexOf(fields, right.Name) + 1;
            if (lhs == 0 || rhs == 0 || left.Name == VariableScopeNames.Wildcard || right.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int success = Label();
            int error = Label();
            int invalid = Label();
            EmitBranchFrame(1, 0);
            owner.EmitConstant(initial, 1);
            var previous = EmitBranchCall(first, location);
            owner.EmitConstant(suffix, 1);
            previous = EmitBranchCall(second, previous);
            previous = EmitBranchCall(read, previous);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            bool ascending = CompareAtoms(ok, failed) < 0;
            owner.EmitAtomSelection(
                1,
                invalid,
                ascending ? ok.Name : failed.Name,
                ascending ? success : error,
                ascending ? failed.Name : ok.Name,
                ascending ? error : success
            );
            Mark(success);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                2,
                record,
                tuple.Items.Count
            );
            owner.EmitTuplePart(2, lhs, 0);
            owner.EmitTuplePart(2, rhs, 1);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            EmitAppend();
            EmitTailLocal(owner.LocalCallTarget(convert.Function, 1, target), 1, 0);
            Mark(error);
            EmitOwnedRecordHeap(6, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapper.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(raise, 1, location);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitSavedPairLookup(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom record }, Erlang.Pattern.Variable table,
                    Erlang.Pattern.Variable context]
                    }, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple { Items: [Expr.Variable subject, Expr.Literal tag] } },
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable index, Expr.Variable id] } lookup, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable hit] }] }],
                                Body: Expr.Variable found
                            },
                            {
                                Guard: null, Patterns: [var other], Body: Expr.Sequence
                                {
                                    Items: [
                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable computed,
                                        Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable arg, var seed] } read
                                    },
                            Expr.Call { Arguments: [Expr.Variable target, Expr.Tuple { Items: [Expr.Variable k, Expr.Variable v] }] } insert,
                            Expr.Variable result]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    table,
                    context,
                    input,
                    key,
                    hit
                ) || !DistinctBindings(
                    table,
                    context,
                    input,
                    key,
                    computed
                )
                || !IsWildcard(ignored) || !IsWildcard(other) || key.Name != id.Name || k.Name != key.Name
                || subject.Name != input.Name || index.Name != table.Name || found.Name != hit.Name
                || source.Name != context.Name || arg.Name != input.Name || target.Name != table.Name
                || v.Name != computed.Name || result.Name != computed.Name || !AttributeLiteral.TryNormalizeConstant(seed, out Term initial)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(insert, out _))
            {
                return false;
            }

            int miss = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record,
                3
            );
            EmitFrameAllocation(2, 4, 3);
            SaveOutgoingX(1, 3);
            SaveRequestField(0, 2, 2);
            owner.EmitTupleHeader(YRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(tag.Value);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            var previous = EmitBranchCall(lookup, location);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, miss);
            owner.Op(IsNil, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitFrameReturn(4);
            Mark(miss);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(initial, 2);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2, 3]);
            previous = EmitBranchCall(read, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 1);
            EmitBranchCall(insert, previous);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitNestedKeyLookup(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple record, Erlang.Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable subject, Expr.Literal position, Expr.Variable list] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple tuple] }],
                            Body: Expr.Variable answer
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal result }]
                    } decision
                }]
                || ReadSingleTupleField(record) is not { Field: Erlang.Pattern.Variable source } shape || !DistinctBindings(key, source)
                || key.Name != subject.Name || list.Name != source.Name || !missing.Equals(result.Value)
                || ReadIndependentFields(tuple, [key.Name, source.Name]) is not { } fields || !fields.TryGetValue(answer.Name, out int index)
                || !TryResolveOrdinaryCallTarget(lookup, out _))
            {
                return false;
            }

            int other = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                shape.Tag,
                record.Items.Count
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(0, shape.Index, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(position.Value, 1);
            var previous = EmitBranchCall(lookup, location);
            EmitCheckedPairSelector(tag, other, invalid);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, tuple.Items.Count, invalid);
            owner.EmitTuplePart(1, index, 0);
            owner.EmitFrameReturn();
            Mark(other);
            owner.EmitAtomTest(0, missing.Name, invalid);
            owner.EmitFrameReturn();
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision) is { } at && at != previous ? at : null);

            return true;
        }

        private bool TryEmitBoundedPrefix(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable initial], Body: Expr.Variable done },
                {
                    Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable key, Erlang.Pattern.Variable saved],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Prefix,
                            Arguments: [Expr.Variable prefix, Expr.Variable subject]
                        } test
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple fallback], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable other, Erlang.Pattern.Variable last], Body: Expr.Variable result
                }]
                || !IsEmptyListPattern(nil) || unused.Name == initial.Name || IsWildcard(initial) || initial.Name != done.Name
                || !TryReadPatternAlias(alias, out var whole, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || !DistinctBindings(
                    whole,
                    rest,
                    key,
                    saved
                ) || ReadIndependentFields(tuple, [whole.Name, rest.Name, key.Name, saved.Name]) is not { } fields
                || !fields.TryGetValue(left.Name, out int index) || prefix.Name != left.Name || key.Name != right.Name || key.Name != subject.Name
                || tuple.Items.Count != fallback.Items.Count || !IndependentVariables(
                    fallback.Items,
                    tail,
                    other,
                    last
                )
                || IsWildcard(last) || last.Name != result.Name || !ReadBooleanBranches(choice, out var yes, out var no)
                || !Checks(
                    yes,
                    whole.Name,
                    rest.Name,
                    key.Name
                ) || !Checks(
                    no,
                    saved.Name,
                    rest.Name,
                    key.Name
                )
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            int alternate = Label();
            int empty = Label();
            int leave = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, tuple.Items.Count, failure);
            owner.EmitTuplePart(3, index, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, leave);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            EmitBranchCall(test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, alternate);
            ContinueWith(0);
            Mark(alternate);
            ContinueWith(2);
            Mark(empty);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            Mark(leave);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            bool Checks(
                Expr branch,
                string value,
                string list,
                string item
            ) =>
                branch is Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable a, Expr.Variable b, Expr.Variable c]
                } call && call.Function == function.Name
                && a.Name == list && b.Name == item && c.Name == value;

            void ContinueWith(int slot)
            {
                ReloadOutgoingY(slot, 2);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(1, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            }
        }
    }
}
