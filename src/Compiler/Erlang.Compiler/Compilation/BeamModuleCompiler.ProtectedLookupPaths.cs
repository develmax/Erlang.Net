using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedLookupPaths(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (1 or 2) || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [var row])
            {
                return false;
            }

            if (row.Guard is not null)
            {
                return TryEmitLookupEffects(row, failure);
            }
            if (row.Body is Expr.Case choice)
            {
                return TryEmitLookupConsumer(row, choice);
            }
            if (row.Body is not Expr.Try
                {
                    After: null, Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }],
                            Body: var handler
                        }]
                } attempt
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(stack) || !TryFoldSourceConstant(handler, out var caught))
            {
                return false;
            }

            return TryEmitNestedLookup(row, attempt, caught) || TryEmitMappedLookup(
                row,
                attempt,
                caught,
                failure
            );
        }

        private static int? ReadOnlyProjection(Erlang.Pattern.Tuple tuple)
        {
            int index = -1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (!IsWildcard(tuple.Items[i]))
                {
                    if (index >= 0)
                    {
                        return null;
                    }

                    index = i;
                }
            }

            return index < 0 ? null : index;
        }

        // A local wrapper around a lookup can return an atom or a tuple.
        // This is not a proof of width. Check the shape before extraction,
        // keeping the entire returned value for a potential badmatch.
        private BeamSourceLocation EmitLookupCheck(
            Expr.Call call,
            Term key,
            int width,
            int failure,
            bool endTry
        )
        {
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(call, location);
            if (endTry)
            {
                owner.Op(TryEnd, YRegisterTag, 0);
            }
            if (ReadCallResultUnion(call) == (AtomTypeBits | TupleTypeBits))
            {
                owner.Op(IsTuple, LabelTag, failure);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, width);
            }
            else
            {
                owner.EmitTupleCheck(0, width, failure);
            }

            return at;
        }

        private bool TryEmitLookupEffects(Clause row, int failure)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Call guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple tuple,
                            Value: Expr.Call { Arguments: [var key, Expr.Variable source] } lookup
                        } match,
                        Expr.Call first, Expr.Call last]
                    }
                }
                || !IsTotalTypeGuard(guard) || !MatchesVariables(guard.Arguments, input)
                || source.Name != input.Name || !TryFoldSourceConstant(key, out var value) || !BindColumnCall(ref lookup)
                || ReadOnlyProjection(tuple) is not int index || tuple.Items[index] is not Erlang.Pattern.Variable field
                || !DistinctBindings(input, field) || !MatchesVariables(first.Arguments, input, field)
                || !MatchesVariables(last.Arguments, input, field) || !BindColumnCall(ref first) || !BindColumnCall(ref last))
            {
                return false;
            }

            int bad = Label();
            owner.Op(TypeGuardOpcode(guard), LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitBranchFrame(1, 1);
            var at = EmitLookupCheck(
                lookup,
                value,
                tuple.Items.Count,
                bad,
                endTry: false
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                index,
                0
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(last, 2, at);
            EmitColumnMatchFailure(
                bad,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private void EmitLookupHandler(int handler, Term caught)
        {
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitConstant(caught, 0);
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitNestedLookup(Clause row, Expr.Try attempt, Term caught)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable input] || attempt is not
                {
                    Body: Expr.Call { Arguments: [var key, Expr.Variable source] } lookup,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple outer],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                    },
                    { Guard: null, Patterns: [var any], Body: var fallback }]
                }
                || source.Name != input.Name || !TryFoldSourceConstant(key, out var value) || !BindColumnCall(ref lookup)
                || !IsWildcard(any) || !TryFoldSourceConstant(fallback, out var other)
                || ReadOnlyProjection(outer) is not int index || outer.Items[index] is not Erlang.Pattern.Tuple inner
                || ReadSingleFieldPattern(inner.Items) is not { } child || !DistinctBindings(input, child.Variable)
                || child.Variable.Name != result.Name)
            {
                return false;
            }

            int miss = Label();
            int handler = Label();
            EmitFrameAllocation(1, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitLookupCheck(
                lookup,
                value,
                outer.Items.Count,
                miss,
                endTry: true
            );
            owner.EmitTuplePart(0, index, 0);
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                0,
                child.Tag,
                inner.Items.Count
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, child.Field, 0);
            EmitResultWrapper(tag, XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(other, 0);
            owner.EmitFrameReturn(1);
            EmitLookupHandler(handler, caught);

            return true;
        }

        // A match in the protected body is distinct from an of-clause.
        // All field checks must still raise badmatch on the original term
        // with a live catch tag, including exact length of the nested list.
        private bool TryEmitMappedLookup(
            Clause row,
            Expr.Try attempt,
            Term caught,
            int failure
        )
        {
            if (row.Patterns is not [Erlang.Pattern.Variable input, var record]
                || ReadEventRecord(record) is not { Alias: { } alias, Fields.Count: 0 } shape
                || attempt is not
                {
                    Clauses: [], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok }, MapPattern
                                {
                                    Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Tuple tuple }]
                                }]
                            },
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable source, Expr.Tuple { Items: [var tag, Expr.Variable forwarded] }]
                            } query
                        } match,
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable output] }]
                    }
                }
                || source.Name != input.Name || forwarded.Name != alias.Name
                || !TryFoldSourceConstant(tag, out var prefix) || !BindColumnCall(ref query)
                || tuple.Items is not [Erlang.Pattern.Literal { Value: Atom kind }, .., Erlang.Pattern.List
                {
                    Items: [.., Erlang.Pattern.Variable projected], Tail: null
                } list]
                || !DistinctBindings(input, alias, projected) || projected.Name != output.Name
                || !list.Items.SkipLast(1).All(IsWildcard)
                || tuple.Items.Skip(1).SkipLast(1).Any(p => p is not Erlang.Pattern.Literal && !IsWildcard(p)))
            {
                return false;
            }

            int handler = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                shape.Tag,
                shape.Count
            );
            EmitFrameAllocation(2, 1, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitBranchCall(query, location);
            owner.EmitCatchTagTest(0, ok.Name, invalid);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                invalid,
                (key, XRegisterTag, 1)
            );
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                kind,
                tuple.Items.Count
            );
            for (int column = 1; column < tuple.Items.Count - 1; column++)
            {
                if (tuple.Items[column] is Erlang.Pattern.Literal expected)
                {
                    owner.EmitTuplePart(1, column, 2);
                    EmitColumnComparison(2, expected.Value, invalid);
                }
            }

            owner.EmitTuplePart(1, tuple.Items.Count - 1, 1);
            for (int index = 1; index < list.Items.Count; index++)
            {
                owner.EmitNonemptyList(1, invalid);
                owner.Op(GetTail, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
            }

            owner.EmitNonemptyList(1, invalid);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            owner.Op(TryEnd, YRegisterTag, 0);
            EmitOwnedRecordHeap(3, 3);
            EmitResultWrapper(wrapper, XRegisterTag, 2);
            owner.EmitFrameReturn(1);
            EmitLookupHandler(handler, caught);
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        // Every returning arm of the local producer must be a pair. An
        // unchecked exit can only be elided if both its tag and every
        // literal inspected in the consumer have been proved. Exceptions
        // escaping the producer never reach the case.
        private bool ProvesLookupAlternatives(
            Expr.Call call,
            Atom success,
            Atom other,
            Term? required
        )
        {
            if (!HasOrdinaryClosedTryTarget(call) || success.Equals(other))
            {
                return false;
            }

            var producer = localFunctions[(call.Function, call.Arguments.Count)];
            bool positive = false;
            bool negative = false;

            bool Proves(Expr body)
            {
                switch (body)
                {
                    case Expr.Try { After: null } attempt:
                        return (attempt.Clauses.Count == 0
                            ? Proves(attempt.Body)
                            : attempt.Clauses.All(row => Proves(row.Body)))
                            && attempt.Catches.All(row => Proves(row.Body));
                    case Expr.Case selection:
                        return selection.Clauses.All(row => Proves(row.Body));
                    case Expr.Sequence { Items: [.., var result] }:
                        return Proves(result);
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var field] }:
                        if (tag.Equals(success))
                        {
                            positive = true;

                            return true;
                        }
                        if (tag.Equals(other) && (required is null || TryFoldSourceConstant(field, out var literal)
                            && TermOrder.Compare(required, literal, exact: true) == 0))
                        {
                            negative = true;

                            return true;
                        }

                        return false;
                    default:
                        return false;
                }
            }

            return !producer.IsInlineFailure && producer.Clauses.All(row => Proves(row.Body)) && positive && negative;
        }

        private bool TryEmitLookupConsumer(Clause row, Expr.Case choice)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable input, ..] || IsWildcard(input)
                || choice is not
                {
                    Value: Expr.Call query,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom found }, Erlang.Pattern.Variable field]
                        }], Body: var action
                    },
                    { Guard: null } second]
                }
                || !MatchesVariables(query.Arguments, input) || !DistinctBindings(input, field))
            {
                return false;
            }

            if (row.Patterns.Count == 1 && action is Expr.Call forward && MatchesVariables(forward.Arguments, input, field)
                && BindColumnCall(ref forward) && second.Patterns is [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom missing }, Erlang.Pattern.Literal expected]
                }] && TryFoldSourceConstant(second.Body, out var fallback)
                && ProvesLookupAlternatives(
                    query,
                    found,
                    missing,
                    expected.Value
                ))
            {
                int miss = Label();
                EmitBranchFrame(1, 0);
                var at = EmitBranchCall(query, location);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, found.Name, miss);
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(forward, 1, at);
                Mark(miss);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (row.Patterns is not [_, Erlang.Pattern.Variable option]
                || !ReadRebuiltPair(second, out var alternative, out var reason)
                || !DistinctBindings(input, option, reason) || !DistinctBindings(input, option, field)
                || action is not Expr.Try
                {
                    After: null, Body: Expr.Call effect,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal expectedResult], Body: var normal }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind }, var ignored, var stack]
                            }], Body: var recovery
                        }]
                } attempt
                || !MatchesVariables(effect.Arguments, input) || !BindColumnCall(ref effect)
                || !ProvesLookupAlternatives(
                    query,
                    found,
                    alternative,
                    null
                )
                || ReadLookupContinuation(
                    normal,
                    input,
                    option,
                    field,
                    []
                ) is not { } success
                || ReadLookupContinuation(
                    recovery,
                    input,
                    option,
                    field,
                    [ignored, stack]
                ) is not { } retry)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            int unchanged = Label();
            int failed = Label();
            EmitFrameAllocation(2, 4);
            owner.EmitSlotKills([0, 3]);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var previous = EmitBranchCall(query, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, found.Name, unchanged);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(2, 0);
            var result = EmitBranchCall(effect, previous);
            owner.Op(TryEnd, YRegisterTag, 3);
            EmitColumnComparison(0, expectedResult.Value, failed);
            success(result);
            EmitMatchedExceptionClass(
                handler,
                3,
                kind,
                propagate
            );
            retry(location);
            EmitUncaughtException(propagate);
            Mark(unchanged);
            owner.EmitFrameReturn(4);
            Mark(failed);
            if (attempt.SourceLine > 0)
            {
                owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
            }

            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }

        private Action<BeamSourceLocation>? ReadLookupContinuation(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable option,
            Erlang.Pattern.Variable field,
            Erlang.Pattern[] caught
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call transform }, Expr.Call next]
                }
                || !DistinctBindings(
                    input,
                    option,
                    field,
                    updated
                )
                || !IndependentVariables(
                    caught,
                    input,
                    option,
                    field,
                    updated
                )
                || !MatchesVariables(transform.Arguments, option)
                || !MatchesVariables(
                    next.Arguments,
                    input,
                    field,
                    updated
                )
                || !BindColumnCall(ref transform) || !BindColumnCall(ref next))
            {
                return null;
            }

            // Both the normal exit and try_case have released the tag.
            // Move the field into that dead slot before trimming. A failed
            // try-of pattern and an unmatched class must retain the frame.
            return previous =>
            {
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(2, 2);
                var at = EmitBranchCall(transform, previous);
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(next, 2, at);
            };
        }
    }
}
