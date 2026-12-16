using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CallbackArm(
            int InnerCount,
            int FailureCount,
            Action<int, int> Emit,
            Action<int>? EmitFailures = null
        );

        private bool TryEmitCallbackMatrix(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 2 || function.Clauses.Count < 4 || function.Clauses[^1] is not
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable fallback] } other
                || !DistinctBindings(input, fallback) || ReadCallbackAction(
                    other.Body,
                    fallback,
                    [input],
                    null,
                    true
                ) is not { } unknown)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, CallbackArm>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state] } || IsWildcard(state))
                {
                    return false;
                }

                Erlang.Pattern.Variable? whole = null;
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var bound, out pattern) || !DistinctBindings(state, bound))
                    {
                        return false;
                    }

                    whole = bound;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                    || tuple.Items.Count is < 2 or > 4 || !IndependentVariables(tuple.Items.Skip(1), whole is null ? [state] : [state, whole]))
                {
                    return false;
                }

                var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                var plan = ReadCallbackAction(
                    row.Body,
                    state,
                    fields,
                    whole,
                    false
                );
                if (plan is null)
                {
                    return false;
                }

                if (!groups.TryGetValue(tuple.Items.Count, out var tags))
                {
                    tags = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(tuple.Items.Count, tags);
                }
                if (!tags.TryAdd(tag, plan))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || groups.Any(pair => (pair.Key == 4) != (pair.Value.Count == 1)))
            {
                return false;
            }

            var starts = new Dictionary<int, int>();
            var labels = new Dictionary<CallbackArm, (int Start, int Body, int Failures)>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts[width] = Label();
                foreach (var arm in tags.Values.Reverse())
                {
                    int start = tags.Count == 1 ? starts[width] : Label();
                    int body = owner.nextLabel;
                    owner.nextLabel += arm.InnerCount;
                    labels.Add(arm, (start, body, 0));
                }
            }

            int alternate = Label();
            var arms = groups.Reverse().SelectMany(pair => pair.Value.Values.Reverse()).ToArray();
            foreach (var arm in arms)
            {
                var (start, body, _) = labels[arm];
                labels[arm] = (start, body, owner.nextLabel);
                owner.nextLabel += arm.FailureCount;
            }

            owner.EmitTupleArityDispatch(alternate, groups.Keys.Select(width => (width, starts[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(0, 0, 2);
                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(2, tags.First().Key.Name, alternate);
                }
                else
                {
                    for (int i = 1; i < width; i++)
                    {
                        owner.EmitTuplePart(0, i, i + 2);
                    }

                    EmitAtomMatrixSelection(2, alternate, tags.Select(pair => (pair.Key, labels[pair.Value].Start)));
                }

                foreach (var arm in tags.Values.Reverse())
                {
                    var (start, body, failures) = labels[arm];
                    if (tags.Count != 1)
                    {
                        Mark(start);
                    }

                    arm.Emit(body, failures);
                }
            }

            Mark(alternate);
            unknown.Emit(0, 0);
            foreach (var arm in arms)
            {
                arm.EmitFailures?.Invoke(labels[arm].Failures);
            }

            return true;
        }

        private CallbackArm? ReadCallbackAction(
            Expr expression,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields,
            Erlang.Pattern.Variable? alias,
            bool fallback
        )
        {
            if (!fallback && fields.Length == 1 && alias is null && !IsWildcard(fields[0]) && expression is Expr.Case choice)
            {
                return ReadConditionalCallback(choice, state, fields[0]);
            }
            if (!fallback && fields.Length < 3 && alias is null && expression is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable kept] }
                && kept.Name == state.Name)
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitOwnedRecordHeap(3, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                }
                );
            }

            if (expression is not Expr.Sequence { Items: [var effect, Expr.Tuple { Items: [Expr.Literal status, var output] }] }
                || fields.Any(IsWildcard))
            {
                return null;
            }

            if (!fallback && alias is null && output is Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [var change] } update
                && basis.Name == state.Name && update.Arity < RecordUpdateArityLimit && change.Index > 0 && change.Index < update.Arity)
            {
                return ReadCallbackUpdate(
                    effect,
                    state,
                    fields,
                    status.Value,
                    update,
                    change
                );
            }

            if (output is not Expr.Variable retained || retained.Name != state.Name || fields.Length > 2)
            {
                return null;
            }

            if (alias is not null && fields.Length == 2 && effect is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal id, Expr.Variable eventValue] } record, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Literal },
                    { Guard: null, Patterns: [var any], Body: Expr.Call notify }]
                }
                && eventValue.Name == alias.Name && same.Name == alias.Name && IsWildcard(any)
                && MatchesVariables(notify.Arguments, fields) && TryResolveOrdinaryCallTarget(record, out _)
                && TryResolveOrdinaryCallTarget(notify, out _))
            {
                return new(
                    1,
                    0,
                    (join, _) =>
                {
                    EmitFrameAllocation(5, 4);
                    SaveOutgoingX(3, 0);
                    SaveOutgoingX(4, 1);
                    SaveOutgoingX(1, 2);
                    SaveOutgoingX(0, 3);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(id.Value, 0);
                    var previous = EmitBranchCall(record, location);
                    owner.Op(ExactNotEqualTest, LabelTag, join);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitTypedRegister(3, TupleTypeBits, registerTag: YRegisterTag);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(0, 0);
                    owner.EmitSlotKills([0, 1, 3]);
                    EmitBranchCall(notify, previous);
                    Mark(join);
                    EmitSavedStateResult(status.Value, 4, 2);
                }
                );
            }

            if (effect is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            int live = fallback ? 2 : fields.Length + 3;
            if (fields.Length == 2 && MatchesVariables(call.Arguments, fields))
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitFrameAllocation(live, 1);
                    SaveOutgoingX(1, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 3);
                    EmitBranchCall(call, location);
                    EmitSavedStateResult(status.Value, 1, 0);
                }
                );
            }
            if (call.Arguments is not [var text, Expr.List { Tail: null } list] || !MatchesVariables(list.Items, fields)
                || !AttributeLiteral.TryNormalizeConstant(text, out var message))
            {
                return null;
            }

            return new(
                0,
                0,
                (_, _) =>
            {
                EmitFrameAllocation(live, 1, fields.Length * ConsHeapWords);
                SaveOutgoingX(1, 0);
                if (fields.Length == 2)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), null, 0);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, fallback ? 0 : 3), fields.Length == 2 ? 0 : null, 1);
                owner.EmitConstant(message, 0);
                EmitBranchCall(call, location);
                EmitSavedStateResult(status.Value, 1, 0);
            }
            );
        }

        private CallbackArm? ReadCallbackUpdate(
            Expr effect,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields,
            Term tag,
            Expr.RecordUpdate update,
            RecordUpdateField change
        )
        {
            if (fields.Length == 3 && effect is Expr.Call { Arguments: [_, _, _, Expr.RecordAccess access] } call
                && MatchesVariables(call.Arguments.Take(3).ToArray(), fields) && TryResolveOrdinaryCallTarget(call, out _)
                && Matches(access) && change.Value is Expr.Literal value)
            {
                return new(
                    0,
                    1,
                    (_, bad) =>
                {
                    owner.EmitRecordTest(
                        bad,
                        XRegisterTag,
                        1,
                        Term.A(access.Name),
                        access.Arity
                    );
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(1, access.Index, 3);
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 2);
                    owner.EmitTuplePart(0, 3, 0);
                    owner.Op(Swap, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    EmitBranchCall(call, location);
                    EmitOwnedRecordHeap(update.Arity + 1 + 3, 0);
                    EmitOwnedRecordUpdate(
                        update.Arity,
                        YRegisterTag,
                        0,
                        0,
                        [(change.Index, 0, 0, value.Value)]
                    );
                    EmitCallbackPair(tag);
                    owner.EmitFrameReturn(1);
                },
                    bad => Failure(bad, access)
                );
            }

            if (fields.Length == 1 && effect is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.RecordAccess read }
                }
                && DistinctBindings(state, fields[0], result) && fields[0].Name == head.Name && Matches(read)
                && change.Value is Expr.Variable next && next.Name == result.Name)
            {
                return new(
                    0,
                    1,
                    (_, bad) =>
                {
                    owner.EmitRecordTest(
                        bad,
                        XRegisterTag,
                        1,
                        Term.A(read.Name),
                        read.Arity
                    );
                    EmitOwnedRecordHeap(ConsHeapWords + update.Arity + 1 + 3, 4);
                    owner.EmitTuplePart(1, read.Index, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 0, 0);
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(CopyFreshRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, update.Arity);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, change.Index + 1);
                    owner.EmitTypedRegister(0, ConsTypeBits);
                    EmitCallbackPair(tag);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                },
                    bad => Failure(bad, read)
                );
            }

            return null;

            bool Matches(Expr.RecordAccess field) => field.Value is Expr.Variable input && input.Name == state.Name
                && field.Name == update.Name && field.Arity == update.Arity;

            void Failure(int bad, Expr.RecordAccess field)
            {
                Mark(bad);
                if (field.SourceLine > 0)
                {
                    owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
                }

                owner.Op(BadRecord, XRegisterTag, 1);
            }
        }

        private void EmitCallbackPair(Term tag)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private sealed record CallbackChange(
            Expr.Call Call,
            Expr.RecordAccess Field,
            int Index,
            Term Status
        );

        private CallbackChange? ReadCallbackChange(
            Expr match,
            Expr output,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable item,
            params Erlang.Pattern.Variable[] bound
        )
        {
            if (match is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call
                    { Arguments: [Expr.Variable argument, Expr.RecordAccess { Value: Expr.Variable basis } field] } call
                }
                || output is not Expr.Tuple
                {
                    Items: [Expr.Literal status, Expr.RecordUpdate
                    {
                        Value: Expr.Variable original,
                        Fields: [{ Index: var index, Value: Expr.Variable result }]
                    } update]
                }
                || !DistinctBindings([state, item, computed, .. bound]) || !TryResolveOrdinaryCallTarget(call, out _)
                || item.Name != argument.Name || basis.Name != state.Name || original.Name != state.Name || result.Name != computed.Name
                || update.Name != field.Name || update.Arity != field.Arity || index <= 0 || index >= update.Arity || update.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            return new(
                call,
                field,
                index,
                status.Value
            );
        }

        private CallbackArm? ReadConditionalCallback(Expr.Case choice, Erlang.Pattern.Variable state, Erlang.Pattern.Variable item)
        {
            if (choice.Value is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call { Arguments: [Expr.Literal flag] } test,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable input,
                        Right: Expr.Call { Function: AutoImportNames.Node, Arguments.Count: 0 } node
                    }
                }
                || !TryResolveOrdinaryCallTarget(test, out _) || input.Name != item.Name || !owner.ResolvesErlangBif(node)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || no is not Expr.Sequence { Items: [var replace, var result] }
                || ReadCallbackChange(
                    replace,
                    result,
                    state,
                    item
                ) is not { } direct
                || yes is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal key] } lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Literal { Value: Atom second }] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable description, Value: var text },
                            Expr.Call
                            {
                                Arguments: [Expr.Variable message, Expr.List { Items: [Expr.Variable value], Tail: null },
                                Expr.Literal detail, Expr.RecordAccess { Value: Expr.Variable source } field]
                            } report,
                            Expr.Try
                            {
                                Clauses.Count: 0, After: null, Body: Expr.Call
                                {
                                    Arguments: [Expr.Call { Arguments: [Expr.Literal id] } get,
                                Expr.Literal reason]
                                } send, Catches: [
                                    {
                                        Guard: null, Patterns: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exception }, var cause, var stack] }], Body: Expr.Literal
                                    }]
                            },
                            Expr.Tuple { Items: [Expr.Literal status, Expr.Variable retained] }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable operation] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable title, Value: var label },
                            Expr.Call { Arguments: [Expr.Variable formatted, Expr.List { Items: [Expr.Variable subject], Tail: null }] } notice,
                            Expr.Case
                            {
                                Value: Expr.Try
                                {
                                    Clauses.Count: 0, After: null,
                                    Body: Expr.Call
                                    {
                                        Arguments: [Expr.Variable m, Expr.Variable f,
                                    Expr.List { Items: [Expr.Variable arg], Tail: null }]
                                    } invoke, Catches: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, Erlang.Pattern.Variable why, var trace] }],
                                            Body: Expr.Tuple { Items: [Expr.Literal caught, Expr.Variable wrapped] }
                                        }]
                                },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failed },
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom missing }, var extra] }]
                                    }],
                                    Body: Expr.Call { Arguments: [Expr.Variable m2, Expr.Variable f2, var empty] } retry
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failure },
                                        Erlang.Pattern.Variable error]
                                    }], Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Variable thrown] } exit
                                },
                                { Guard: null, Patterns: [var other], Body: Expr.Literal }]
                            },
                            var change, var next]
                        }
                    }]
                } selector
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !DistinctBindings(state, item, description)
                || !AttributeLiteral.TryNormalizeConstant(text, out var panic) || message.Name != description.Name
                || value.Name != item.Name || source.Name != state.Name || retained.Name != state.Name
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(get, out _)
                || !TryResolveOrdinaryCallTarget(send, out _) || !IsWildcard(cause) || !IsWildcard(stack)
                || !DistinctBindings(
                    state,
                    item,
                    module,
                    operation,
                    title,
                    why
                ) || !DistinctBindings(
                    state,
                    item,
                    module,
                    operation,
                    title,
                    error
                )
                || !AttributeLiteral.TryNormalizeConstant(label, out var warning) || formatted.Name != title.Name || subject.Name != item.Name
                || !TryResolveOrdinaryCallTarget(notice, out _) || !IsExpandedApply(invoke) || !IsExpandedApply(retry)
                || m.Name != module.Name || f.Name != operation.Name || arg.Name != item.Name || m2.Name != module.Name || f2.Name != operation.Name
                || !IsNilExpression(empty) || !IsWildcard(kind) || !IsWildcard(trace) || wrapped.Name != why.Name || !failed.Equals(failure)
                || !IndependentVariables(
                    [extra],
                    state,
                    item,
                    module,
                    operation,
                    title
                ) || !IsWildcard(other)
                || error.Name != thrown.Name || !owner.ResolvesErlangBif(exit)
                || ReadCallbackChange(
                    change,
                    next,
                    state,
                    item,
                    module,
                    operation,
                    title
                ) is not { } after)
            {
                return null;
            }

            return new(
                11,
                4,
                Emit,
                Failures
            );

            void Emit(int start, int bad)
            {
                int active = start;
                int handler = start + 1;
                int success = start + 2;
                int propagate = start + 3;
                int custom = start + 4;
                int recover = start + 5;
                int check = start + 6;
                int stop = start + 7;
                int resume = start + 8;
                int ordinary = start + 9;
                int invalid = start + 10;
                EmitFrameAllocation(4, 5);
                owner.EmitSlotKills([0, 1, 4]);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(1, 3);
                owner.EmitConstant(flag.Value, 0);
                var at = EmitBranchCall(test, location);
                EmitBooleanSelector(active, ordinary, invalid);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, node.Function, 0));
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactNotEqualTest, LabelTag, ordinary);
                owner.Operand(YRegisterTag, 2);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.EmitConstant(key.Value, 0);
                var previous = EmitBranchCall(lookup, at);
                EmitTupleArityGuard(0, 2, bad + 2);
                SaveRequestField(0, 0, 1);
                SaveRequestField(0, 1, 0);
                owner.Op(ExactEqualTest, LabelTag, custom);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(first);
                owner.Op(ExactEqualTest, LabelTag, custom);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(second);
                owner.EmitRecordTest(
                    bad,
                    YRegisterTag,
                    3,
                    Term.A(field.Name),
                    field.Arity
                );
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                EmitSavedTuplePart(
                    3,
                    field.Index,
                    XRegisterTag,
                    3
                );
                owner.EmitConstant(detail.Value, 2);
                owner.EmitSlotKills([0, 1, 2]);
                owner.EmitConstant(panic, 0);
                var protection = EmitBranchCall(report, previous);
                owner.Op(TryEnter, YRegisterTag, 4);
                owner.Operand(LabelTag, handler);
                owner.EmitConstant(id.Value, 0);
                protection = EmitBranchCall(get, protection);
                owner.EmitConstant(reason.Value, 1);
                EmitBranchCall(send, protection);
                owner.Op(TryEnd, YRegisterTag, 4);
                JumpTo(success);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 4);
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(exception);
                Mark(success);
                EmitSavedStateResult(status.Value, 5, 3);
                Mark(propagate);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                Mark(custom);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                owner.EmitConstant(warning, 0);
                previous = EmitBranchCall(notice, previous);
                owner.Op(TryEnter, YRegisterTag, 4);
                owner.Operand(LabelTag, recover);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                owner.EmitCallLine(invoke, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                owner.Op(TryEnd, YRegisterTag, 4);
                JumpTo(check);
                Mark(recover);
                owner.Op(TryCase, YRegisterTag, 4);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(caught.Value);
                owner.Operand(XRegisterTag, 1);
                Mark(check);
                owner.EmitCatchTagTest(0, failed.Name, resume);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitCatchTagTest(0, missing.Name, stop);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1]);
                owner.EmitCallLine(retry, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
                JumpTo(resume);
                Mark(stop);
                EmitBranchTail(exit, 5, previous);
                Mark(resume);
                Update(after, bad + 1, previous);
                Mark(ordinary);
                Update(direct, bad + 3, at);
                Mark(invalid);
                EmitTaggedRegisterResult(Term.A(ErlangErrorReasons.BadArgument));
                owner.EmitLine(at);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 5);
            }

            void Update(CallbackChange plan, int bad, BeamSourceLocation previous)
            {
                owner.EmitRecordTest(
                    bad,
                    YRegisterTag,
                    3,
                    Term.A(plan.Field.Name),
                    plan.Field.Arity
                );
                EmitSavedTuplePart(
                    3,
                    plan.Field.Index,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(4, 1);
                EmitBranchCall(plan.Call, previous);
                EmitOwnedRecordHeap(plan.Field.Arity + 1 + 3, 1);
                EmitOwnedRecordUpdate(
                    plan.Field.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(plan.Index, XRegisterTag, 0, null)]
                );
                EmitCallbackPair(plan.Status);
                owner.EmitFrameReturn(1);
            }

            void Failures(int bad)
            {
                Mark(bad);
                EmitSavedRecordFailure(field, 3);
                Mark(bad + 1);
                EmitSavedRecordFailure(after.Field, 3);
                Mark(bad + 2);
                EmitCaseEnd(CaseSourceLocation(selector));
                Mark(bad + 3);
                EmitSavedRecordFailure(direct.Field, 3);
            }
        }
    }
}
