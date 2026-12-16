using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairLookupRoutes(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [{ Guard: null } clause])
                return false;

            if (clause is
                {
                    Patterns: [var shape], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Variable source] } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Tuple
                            {
                                Items: [
                            Expr.Literal { Value: Atom answer }, Expr.Variable result]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal next, Expr.Variable field] } lookup, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Call forward },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal tag, Expr.Variable alternate]
                                    }
                                }]
                            }
                        }]
                    } decision
                }
                && ReadEventRecord(shape) is { Alias: { } whole, Fields.Count: 1 } record && record.Fields.TryGetValue(source.Name, out int position)
                && source.Name != whole.Name && field.Name == source.Name && result.Name == source.Name && alternate.Name == source.Name
                && answer.Equals(tag.Value) && HasDiscardedTupleFields(tuple, whole.Name)
                && tuple.Items.OfType<Erlang.Pattern.Variable>().All(p => p.Name != source.Name)
                && other.Name != whole.Name && other.Name != source.Name && MatchesVariables(forward.Arguments, whole)
                && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(lookup, out _) && TryResolveOrdinaryCallTarget(forward, out _))
            {
                int query = Label();
                int keep = Label();
                int invalid = Label();
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    failure
                );
                EmitFrameAllocation(1, 2);
                SaveOutgoingX(0, 1);
                SaveRequestField(0, position, 0);
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(first.Value, 0);
                var at = EmitBranchCall(read, location);
                EmitProjectionTest(IsTuple, 0, query);
                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
                Reply();
                Mark(query);
                owner.EmitAtomTest(0, missing.Name, invalid);
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(next.Value, 0);
                at = EmitBranchCall(lookup, at);
                owner.EmitAtomTest(0, absent.Name, keep);
                ReloadOutgoingY(1, 0);
                EmitProtectedProjectionTail(forward, 2, at);
                Mark(keep);
                Reply();
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(decision));

                return true;

                void Reply()
                {
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(answer.Name)), (YRegisterTag, 0));
                    owner.EmitFrameReturn(2);
                }
            }

            if (clause is
                {
                    Patterns: [Erlang.Pattern.Variable config, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe, Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable objectName } projection, Right: Expr.Literal expected
                            },
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable inner] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call produce }, Expr.Call apply]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Variable retained }]
                    }
                }
                && DistinctBindings(
                    config,
                    input,
                    inner,
                    bound
                ) && IndependentVariables([ignored], config, input)
                && objectName.Name == inner.Name && retained.Name == input.Name && MatchesVariables(probe.Arguments, input)
                && MatchesVariables(produce.Arguments, config) && MatchesVariables(apply.Arguments, input, bound)
                && TryResolveOrdinaryCallTarget(probe, out _) && TryResolveOrdinaryCallTarget(produce, out _) && TryResolveOrdinaryCallTarget(apply, out _))
            {
                int unchanged = Label();
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(probe, location);
                EmitDetailRecordTest(
                    0,
                    2,
                    ok,
                    unchanged
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitRecordTest(
                    unchanged,
                    XRegisterTag,
                    0,
                    Term.A(projection.Name),
                    projection.Arity
                );
                owner.EmitTuplePart(0, projection.Index, 0);
                owner.Op(ExactEqualTest, LabelTag, unchanged);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected.Value);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                at = EmitBranchCall(produce, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(apply, 1, at);
                Mark(unchanged);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            return TryEmitBoundPairLookup(clause) || TryEmitPrependingLookup(clause) || TryEmitSharedAppendOperand(clause);
        }

        private bool TryEmitBoundPairLookup(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call { Arguments: [Expr.Variable source, ..] } read },
                Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable operand, ..] } split, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: null }],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable start, Right: var extra } append,
                            Expr.Variable end]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                                Body: Expr.Tuple { Items: [var defaultValue, Expr.Variable suffix] }
                            }]
                        } choice]
                    }
                }
                || !DistinctBindings(
                    input,
                    bound,
                    first,
                    second
                ) || !DistinctBindings(input, bound, single)
                || input.Name != source.Name || operand.Name != bound.Name || start.Name != first.Name || end.Name != second.Name || single.Name != suffix.Name
                || !TryFoldSourceConstant(extra, out var literal) || !TryFoldSourceConstant(defaultValue, out var fallback)
                || read.Arguments.Count >= FirstReservedXRegister || split.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(read.Arguments.Skip(1)) is not { } initial || ReadConstantArguments(split.Arguments.Skip(1)) is not { } options
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(split, out _))
                return false;

            int one = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitIndependentCallMoves(initial.Select((arg, i) => (i + 1, arg)).ToList());
            var at = EmitBranchCall(read, location);
            owner.EmitIndependentCallMoves(options.Select((arg, i) => (i + 1, arg)).ToList());
            at = EmitBranchCall(split, at);
            owner.EmitNonemptyList(0, invalid);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, one);
            owner.EmitListParts(
                2,
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            EmitProjectionTest(IsNil, 2, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(literal, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(one);
            EmitProjectionTest(IsNil, 2, invalid);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(fallback);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitPrependingLookup(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable basis] },
                                    Value: Expr.Call read
                                },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call convert },
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, var unused] },
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Variable a,
                                            Right: Expr.Variable b
                                        } append]
                                    } split
                                } match,
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable before, Right: Expr.Variable after } output]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable direct, var discarded] }],
                            Body: Expr.Variable returned
                        }]
                    } choice
                }
                || !DistinctBindings(
                    data,
                    context,
                    input,
                    prefix,
                    basis,
                    result,
                    first
                ) || !DistinctBindings(
                    data,
                    context,
                    input,
                    direct
                )
                || !IndependentVariables(
                    [unused],
                    data,
                    context,
                    input,
                    prefix,
                    basis,
                    result,
                    first
                )
                || !IndependentVariables(
                    [discarded],
                    data,
                    context,
                    input,
                    direct
                )
                || source.Name != data.Name || a.Name != basis.Name || b.Name != result.Name || before.Name != prefix.Name
                || after.Name != first.Name || direct.Name != returned.Name || !MatchesVariables(read.Arguments, context)
                || !MatchesVariables(convert.Arguments, input) || !HasFixedTupleCallResult(read, 2)
                || !new[] { lookup, read, convert, split }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int query = Label();
            int bad = Label();
            int invalid = Label();
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(lookup, location);
            EmitProjectionTest(IsTuple, 0, query);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitFrameReturn(2);
            Mark(query);
            owner.EmitAtomTest(0, empty.Name, invalid);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            at = EmitBranchCall(read, at);
            SaveRequestField(0, 0, 1);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(convert, at);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            at = EmitBranchCall(split, at);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(output.SourceLine, ref at);
            EmitAppendTail(1);
            EmitBinaryDetailBadMatch(bad, match, split);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitSharedAppendOperand(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable a, ..] } first,
                        Right: Expr.Call { Arguments: [Expr.Variable b, ..] } second
                    } append
                }
                || IsWildcard(input) || input.Name != a.Name || input.Name != b.Name
                || first.Arguments.Count >= FirstReservedXRegister || second.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(first.Arguments.Skip(1)) is not { } left || ReadConstantArguments(second.Arguments.Skip(1)) is not { } right
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _))
                return false;

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitIndependentCallMoves(left.Select((arg, i) => (i + 1, arg)).ToList());
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitIndependentCallMoves(right.Select((arg, i) => (i + 1, arg)).ToList());
            at = EmitBranchCall(second, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);

            return true;
        }
    }
}
