using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RejectedProjection(Expr.Call Call, Atom Tag);

        private RejectedProjection? ReadRejectedProjection(
            Expr body,
            Erlang.Pattern.Variable detail,
            Erlang.Pattern.Variable record
        ) =>
            body is Expr.Call
            {
                Arguments: [Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag },
                Expr.Tuple pair]
                }]
            } call
                && MatchesVariables(pair.Items, detail, record) && HasOrdinaryClosedTryTarget(call)
                ? new(call, tag)
                : null;

        private void EmitRejectedProjection(
            RejectedProjection plan,
            bool inRegister,
            BeamSourceLocation previous
        )
        {
            EmitOwnedRecordHeap(6, inRegister ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(inRegister ? XRegisterTag : YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            EmitWrappingPair(plan.Tag, 0);
            EmitProtectedProjectionTail(plan.Call, 3, previous);
        }

        private static bool IsLookupFallback(
            Expr expression,
            Erlang.Pattern.Variable key,
            Term first,
            Term second
        ) =>
            expression is Expr.Tuple { Items: [Expr.Literal head, Expr.Literal middle, Expr.Variable value] }
                && head.Value.Equals(first) && middle.Value.Equals(second) && value.Name == key.Name;

        private bool TryEmitNestedLookupFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key, Erlang.Pattern.Variable context],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable lookupKey, Expr.RecordAccess { Value: Expr.Variable root } table] } query,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom initial }, Expr.Literal { Value: Atom mode }, Expr.RecordAccess value] }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable rows], Body: Expr.Case decision }
                        ]
                        }
                    }]
                || lookupKey.Name != key.Name || root.Name != context.Name || !SameRecord(table, value)
                || decision.Value is not Expr.Call
                {
                    Arguments: [Expr.RecordAccess { Value: Expr.Variable subject } field, Expr.Variable contents]
                } lookup || subject.Name != input.Name || contents.Name != rows.Name
                || decision.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, var any] }], Body: var ignored },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable item] }],
                    Body: Expr.Tuple { Items: [Expr.Variable returned, Expr.Literal { Value: Atom chosen }, Expr.Call join] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var empty }
                ]
                || !IsEffectWildcard(any) || !DistinctBindings(
                    input,
                    key,
                    context,
                    rows,
                    kind,
                    item
                )
                || returned.Name != kind.Name || !MatchesVariables(join.Arguments, input, item)
                || !IsLookupFallback(
                    ignored,
                    key,
                    initial,
                    mode
                ) || !IsLookupFallback(
                    empty,
                    key,
                    initial,
                    mode
                )
                || !TryResolveOrdinaryCallTarget(query, out var source)
                || !TryResolveOrdinaryCallTarget(lookup, out var consumer)
                || !TryResolveOrdinaryCallTarget(join, out var target)
                || !HasCheckedRecordEdge(
                    function,
                    0,
                    field.Name,
                    field.Arity
                ))
            {
                return false;
            }

            int found = Label();
            int scalar = Label();
            int fallback = Label();
            int invalid = Label();
            int badRecord = Label();
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                2,
                new Atom(table.Name),
                table.Arity
            );
            EmitFrameAllocation(function.Arity, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, table.Index, 1);
            ReloadOutgoingY(1, 0);
            var afterQuery = EmitBranchCall(query with { Module = source }, location);
            EmitColumnComparison(0, missing, found);
            EmitOwnedRecordHeap(4, 0);
            EmitSavedRecordField(0, value.Index, 0);
            EmitFallback(XRegisterTag, 0);

            // The context is dead at the second call. Reuse its slot for
            // the discriminant, leaving the selector intact on failure.
            Mark(found);
            EmitSavedRecordField(2, field.Index, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(0, 1);
            var afterLookup = EmitBranchCall(lookup with { Module = consumer }, afterQuery);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(
                0,
                0,
                0,
                outputTag: YRegisterTag
            );
            EmitColumnComparison(
                0,
                skip,
                fallback,
                ExactNotEqualTest,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(join with { Module = target }, afterLookup);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(chosen);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(scalar);
            EmitColumnComparison(0, absent, invalid);
            Mark(fallback);
            EmitOwnedRecordHeap(4, 0);
            EmitFallback(YRegisterTag, 1);
            EmitBinaryCaseFailure(decision, invalid, 0);
            Mark(badRecord);
            if (table.SourceLine > 0)
            {
                owner.EmitLine(new(table.PreprocessorFile ?? location.File, table.SourceLine));
            }
            owner.Op(BadRecord, XRegisterTag, 2);

            return true;

            void EmitFallback(int tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(initial);
                owner.LiteralOperand(mode);
                owner.Operand(tag, register);
                owner.EmitFrameReturn(3);
            }
        }

        // Factor the common prefix {Tag,{Key,...}} once. The selector must
        // survive a failed key comparison for case_clause. Only the last
        // column has both a bound-value test and an absorbing variable arm.
        private bool TryEmitCheckedRecordLookup(FunctionDefinition function, int failure)
        {
            if (TryEmitNestedLookupFallback(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var shape,
                    Erlang.Pattern.Variable context],
                        Body: Expr.Case
                        {
                            Value: Expr.Call query, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom found },
                            Erlang.Pattern.Variable key]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [
                                Expr.Variable search, var position, Expr.Variable table]
                                    } lookup
                                } inner
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom failed },
                            Erlang.Pattern.Variable detail]
                                }], Body: var reject
                            }]
                        } outer
                    }]
                || ReadEventRecord(shape) is not { Alias: { } record, Fields.Count: 2 } entry
                || found.Equals(failed) || !MatchesVariables(query.Arguments, input)
                || !TryResolveOrdinaryCallTarget(query, out var source)
                || search.Name != key.Name || table.Name != context.Name || !TryFoldSourceConstant(position, out var literal)
                || !TryResolveOrdinaryCallTarget(lookup, out var consumer)
                || ReadRejectedProjection(reject, detail, record) is not { } discarded
                || inner.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable expected]
                        }]
                    }], Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal alternate, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable second, Erlang.Pattern.Variable actual]
                        }]
                    }], Body: var mismatch
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var empty }]
                || !tag.Equals(alternate.Value) || first.Name != key.Name || second.Name != key.Name
                || !entry.Fields.TryGetValue(expected.Name, out int comparison)
                || !entry.Fields.TryGetValue(result.Name, out int returned) || comparison == returned
                || !DistinctBindings(
                    input,
                    context,
                    record,
                    key,
                    detail,
                    actual
                )
                || new[] { input, context, key, detail, actual }.Any(binding => entry.Fields.ContainsKey(binding.Name))
                || ReadRejectedProjection(mismatch, actual, record) is not { } wrong
                || ReadRejectedProjection(empty, key, record) is not { } missing)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                1,
                entry.Tag.Name,
                entry.Count
            ))
            {
                EmitDetailRecordTest(
                    1,
                    entry.Count,
                    entry.Tag,
                    failure
                );
            }

            int success = Label();
            int unequal = Label();
            int scalar = Label();
            int error = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitFrameAllocation(function.Arity, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var afterQuery = EmitBranchCall(query with
            {
                Module = source
            }, location);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badOuter
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            if (AtomDispatchOrder.Compare(failed, found) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    badOuter,
                    failed.Name,
                    error,
                    found.Name,
                    success
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    badOuter,
                    found.Name,
                    success,
                    failed.Name,
                    error
                );
            }

            Mark(success);
            owner.EmitConstant(literal, 1);
            ReloadOutgoingY(1, 2);
            EmitFrameInitialization(1, 2);
            ReloadOutgoingY(0, 0);
            var afterLookup = EmitBranchCall(lookup with
            {
                Module = consumer
            }, afterQuery);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                badInner,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                badInner
            );
            owner.EmitTuplePart(1, 0, 2);
            EmitReceiveCompare(
                2,
                0,
                badInner,
                false
            );
            owner.EmitTuplePart(1, 1, 0);
            EmitSavedRecordField(2, comparison, 1);
            owner.EmitRegisterEquality(0, 1, unequal);
            EmitSavedRecordField(2, returned, 0);
            owner.EmitFrameReturn(3);
            Mark(unequal);
            EmitRejectedProjection(wrong, true, afterLookup);
            Mark(scalar);
            EmitColumnComparison(0, absent, badInner);
            EmitRejectedProjection(missing, false, afterLookup);
            Mark(error);
            EmitRejectedProjection(discarded, false, afterQuery);
            if (inner.SourceLine == lookup.SourceLine && inner.PreprocessorFile == lookup.PreprocessorFile)
            {
                EmitBooleanCaseFailure(badInner, null);
            }
            else
            {
                EmitBinaryCaseFailure(inner, badInner, 0);
            }
            EmitBinaryCaseFailure(outer, badOuter, 0);

            return true;
        }
    }
}
