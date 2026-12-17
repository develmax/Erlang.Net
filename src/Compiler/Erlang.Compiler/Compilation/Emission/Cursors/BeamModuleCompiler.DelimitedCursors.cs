using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DelimitedCursorAdvance(
            Term Marker,
            Expr.Call Target,
            Term Added,
            long Lower,
            long Upper
        );

        private DelimitedCursorAdvance? ReadDelimitedCursorAdvance(Clause clause, bool span)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker, Erlang.Pattern.Variable next], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable options, Erlang.Pattern.Variable state],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable rest },
                    Expr.Variable kept, Expr.Variable saved, var initial]
                    } call
                }
                || !DistinctBindings(
                    next,
                    tail,
                    options,
                    state
                ) || value.Name != next.Name || rest.Name != tail.Name
                || kept.Name != options.Name || saved.Name != state.Name || !TryFoldSourceConstant(initial, out var added)
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            if (span)
            {
                return clause.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }
                    && ReadInclusiveListIntegerBound(a, next.Name, true) is long low
                    && ReadInclusiveListIntegerBound(b, next.Name, false) is long high
                    && low <= high && low >= int.MinValue && high <= int.MaxValue
                    ? new(
                        marker.Value,
                        call,
                        added,
                        low,
                        high
                    ) : null;
            }

            return clause.Guard is Expr.Binary
            {
                Operator: ErlangOperators.NumericEqual, Left: Expr.Variable input,
                Right: Expr.Literal { Value: Integer key }
            } && input.Name == next.Name
                && key.Value >= int.MinValue && key.Value <= int.MaxValue
                ? new(
                    marker.Value,
                    call,
                    added,
                    (long)key.Value,
                    (long)key.Value
                ) : null;
        }

        private bool ProvesProperCursor(FunctionDefinition function)
        {
            if (owner.HasListEntryFactWithCallResults((function.Name, function.Arity), 0)
                || owner.HasProperListEntryFact((function.Name, function.Arity), 0))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            var seen = new HashSet<(string Name, int Arity)>();
            var pending = new Queue<FunctionDefinition>();
            pending.Enqueue(function);
            bool seeded = false;
            while (pending.TryDequeue(out var entry))
            {
                if (!seen.Add((entry.Name, entry.Arity)))
                {
                    continue;
                }

                if (!CanEmitClosedTryTuple(entry) || !HasOnlyLocalCalls(entry, entry.Arity, Accepts))
                {
                    return false;
                }
            }

            return seeded;

            bool Accepts(FunctionDefinition caller, Expr.Call call)
            {
                Expr value = call.Arguments[0];
                while (value is Expr.List { Tail: { } rest })
                {
                    value = rest;
                }

                if (IsNilExpression(value) || value is Expr.List { Tail: null })
                {
                    seeded = true;

                    return true;
                }

                if (value is not Expr.Variable variable)
                {
                    return false;
                }

                var clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, call));
                if (clause is null)
                {
                    return false;
                }

                if (clause.Patterns is [Erlang.Pattern.Variable first, ..] && first.Name == variable.Name
                    || clause.Patterns is [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable tail }, ..] && tail.Name == variable.Name)
                {
                    pending.Enqueue(caller);

                    return true;
                }

                // The binding must actually dominate this invocation. The producer
                // must return a fresh proper list in that field on every normal exit.
                if (clause.Body is not Expr.Sequence body)
                {
                    return false;
                }

                foreach (var step in body.Items)
                {
                    if (LocalFunctionEntries.Walk(step).Any(node => ReferenceEquals(node, call)))
                    {
                        return false;
                    }

                    if (step is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable field] },
                            Value: Expr.Call source
                        } && field.Name == variable.Name
                        && HasOrdinaryClosedTryTarget(source)
                        && localFunctions[(source.Function, source.Arguments.Count)].Clauses.All(ProducesListField))
                    {
                        seeded = true;

                        return true;
                    }
                }

                return false;
            }

            bool ProducesListField(Clause row)
            {
                Expr result = row.Body is Expr.Sequence { Items: [.., var final] } ? final : row.Body;

                return result is Expr.Tuple
                {
                    Items: [_, Expr.Call
                    {
                        Function: AutoImportNames.BinaryToList,
                        DynamicRemote: false, Arguments.Count: 1
                    } conversion]
                } && owner.ResolvesErlangBif(conversion);
            }
        }

        private bool TryEmitDelimitedRangeCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var first, var second, var scalar,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable context, Erlang.Pattern.Variable list],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next, Expr.Variable saved,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous }]
                    } recur
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable skip, Erlang.Pattern.Variable result], Body: Expr.Call done }]
                || ReadDelimitedCursorAdvance(first, true) is not { } a || ReadDelimitedCursorAdvance(second, true) is not { } b
                || ReadDelimitedCursorAdvance(scalar, false) is not { } c || a.Upper >= b.Lower
                || !Same(a, b) || !Same(a, c) || !DistinctBindings(
                    head,
                    tail,
                    context,
                    list
                )
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || tail.Name != next.Name
                || context.Name != saved.Name || head.Name != item.Name || list.Name != previous.Name
                || !IsEmptyListPattern(nil) || IsWildcard(result) || skip.Name == result.Name
                || !MatchesVariables(done.Arguments, result) || !TryResolveOrdinaryCallTarget(done, out var target))
            {
                return false;
            }

            bool proper = ProvesProperCursor(function);
            int failure = owner.nextLabel - 2;
            int accepted = Label();
            int single = Label();
            int ordinary = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(a.Marker);
            owner.EmitNonemptyList(0, ordinary);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 4);
            owner.Op(IsGreaterOrEqual, LabelTag, single);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(Term.I(a.Lower));
            owner.Op(IsLess, LabelTag, accepted);
            owner.LiteralOperand(Term.I(a.Upper));
            owner.EmitTypedRegister(4, AnyTypeBits, lower: a.Lower);
            owner.Op(IsGreaterOrEqual, LabelTag, single);
            owner.EmitTypedRegister(4, AnyTypeBits, lower: a.Upper);
            owner.LiteralOperand(Term.I(b.Lower));
            owner.Op(IsGreaterOrEqual, LabelTag, single);
            owner.LiteralOperand(Term.I(b.Upper));
            owner.EmitTypedRegister(4, AnyTypeBits, lower: b.Lower);
            Mark(accepted);
            owner.EmitConstant(a.Added, 3);
            EmitRegisterTailTarget(a.Target, 4);
            Mark(single);
            owner.Op(NumericEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(Term.I(c.Lower));
            owner.EmitConstant(c.Added, 3);
            EmitRegisterTailTarget(c.Target, 4);
            Mark(ordinary);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(recur, 3);
            Mark(end);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }

            owner.MoveToX0(XRegisterTag, 2);
            EmitRegisterTailTarget(done with { Module = target }, 1);

            return true;

            static bool Same(DelimitedCursorAdvance left, DelimitedCursorAdvance right) =>
                TermOrder.Compare(left.Marker, right.Marker, exact: true) == 0
                && left.Target.Function == right.Target.Function && TermOrder.Compare(left.Added, right.Added, exact: true) == 0;
        }

        private static (Expr.Binary Append, Term Marker)? ReadDelimitedAppend(
            Expr expression, Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable tail
        ) => expression is Expr.Binary
        {
            Operator: ErlangOperators.Append, Left: Expr.Variable lhs,
            Right: Expr.List { Items: [Expr.Literal marker], Tail: Expr.Variable rhs }
        } join
            && lhs.Name == prefix.Name && rhs.Name == tail.Name ? (join, marker.Value) : null;

        private bool TryEmitDelimitedSearchCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal delimiter], Tail: Erlang.Pattern.Variable suffix },
                        Erlang.Pattern.Variable options, Erlang.Pattern.Variable state, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key, Value: Expr.Call
                            {
                                Module: ListModuleNames.Module,
                                Function: ListModuleNames.Reverse, DynamicRemote: false
                            } reverse
                        },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.KeySearch,
                                DynamicRemote: false, Arguments: [Expr.Variable requested, Expr.Literal index, Expr.Variable source]
                            } search,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable payload] }]
                                }],
                                Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Call convert] } found
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }],
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Variable c, Expr.Variable d, Expr.List
                                    {
                                        Items: [Expr.Literal lead], Tail: { } appended
                                    }]
                                } absent
                            }]
                        } choice]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable config, Erlang.Pattern.Variable previous, Erlang.Pattern.Variable items],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next, Expr.Variable saved, Expr.Variable before,
                        Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable prior }]
                    } step
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable keep, Erlang.Pattern.Variable list, Erlang.Pattern.Variable prefix],
                    Body: Expr.Call { Arguments: [var empty, Expr.Variable kept, Expr.List { Items: [var combined], Tail: null }] } complete
                }]
                || !DistinctBindings(
                    suffix,
                    options,
                    state,
                    accumulator,
                    key,
                    payload
                )
                || !MatchesVariables(reverse.Arguments, accumulator) || requested.Name != key.Name || source.Name != options.Name
                || same.Name != key.Name || suffix.Name != a.Name || options.Name != b.Name || suffix.Name != c.Name || options.Name != d.Name
                || !MatchesVariables(convert.Arguments, payload, state) || !TryResolveOrdinaryCallTarget(convert, out var module)
                || ReadDelimitedAppend(appended, accumulator, state) is not { } rejected
                || !DistinctBindings(
                    head,
                    tail,
                    config,
                    previous,
                    items
                ) || tail.Name != next.Name || config.Name != saved.Name
                || previous.Name != before.Name || head.Name != item.Name || prior.Name != items.Name || step.Function != function.Name
                || !IsEmptyListPattern(nil) || !DistinctBindings(keep, list, prefix) || !IsNilExpression(empty) || kept.Name != keep.Name
                || ReadDelimitedAppend(combined, prefix, list) is not { } rest
                || !HasOrdinaryClosedTryTarget(found) || !HasOrdinaryClosedTryTarget(absent)
                || !HasOrdinaryClosedTryTarget(step) || !HasOrdinaryClosedTryTarget(complete))
            {
                return false;
            }

            bool proper = ProvesProperCursor(function);
            int failure = owner.nextLabel - 2;
            int missing = Label();
            int ordinary = Label();
            int end = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(delimiter.Value);
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(reverse, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(4, 2);
            owner.EmitConstant(index.Value, 1);
            at = EmitBranchCall(search, at);
            EmitCheckedPairSelector(tag, missing, invalid);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, 2, invalid);
            owner.EmitTuplePart(1, 0, 2);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.EmitTuplePart(1, 1, 0);
            ReloadOutgoingY(3, 1);
            RetirePrefix();
            var converted = EmitBranchCall(convert with { Module = module }, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                found,
                null,
                [],
                []
            ), converted, 2);

            Mark(missing);
            owner.EmitAtomTest(0, atom.Name, invalid);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            PrependMarker(rejected.Marker, YRegisterTag, 3);
            ReloadOutgoingY(2, 0);
            RetirePrefix();
            owner.EmitArithmeticLine(rejected.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(lead.Value), 0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                absent,
                null,
                [],
                []
            ), at, 2);

            Mark(ordinary);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 3, 3);
            EmitRegisterTailTarget(step, 4);
            Mark(end);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }

            EmitFrameAllocation(4, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            PrependMarker(rest.Marker, XRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 3);
            at = location;
            owner.EmitArithmeticLine(rest.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(Nil.Value, 0);
            EmitPreparedFrameTail(new EntryCall(
                complete,
                null,
                [],
                []
            ), at, 1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void RetirePrefix()
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 2);
            }

            void PrependMarker(Term constant, int kind, int register)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(constant);
                owner.Operand(kind, register);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
