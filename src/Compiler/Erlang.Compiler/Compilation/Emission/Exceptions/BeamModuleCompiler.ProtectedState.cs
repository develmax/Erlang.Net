using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedStateCall(
            int Width,
            Atom Tag,
            int Argument,
            Expr.Call Call,
            int Compare,
            Atom TagResult,
            CaughtProduct Catch
        );

        private bool ProvesAtomAndListProduct(Expr.Call call)
        {
            if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative((call.Function, call.Arguments.Count))
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || target.Clauses is not [
                    {
                        Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call { Module: null, DynamicRemote: false } atom },
                            Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call { Module: null, DynamicRemote: false } list },
                            Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                        ]
                        }
                    }
                ] || !DistinctBindings(first, second) || first.Name != left.Name || second.Name != right.Name
                || owner.IsDeclaredNative((atom.Function, atom.Arguments.Count)) || owner.IsDeclaredNative((list.Function, list.Arguments.Count))
                || !localFunctions.TryGetValue((atom.Function, atom.Arguments.Count), out var predicate)
                || !localFunctions.TryGetValue((list.Function, list.Arguments.Count), out var producer)
                || predicate.IsInlineFailure || predicate.Clauses.Count == 0 || !predicate.Clauses.All(row => OnlyAtoms(row.Body))
                || !ProvesGroundPairList(producer))
            {
                return false;
            }

            return true;

            bool OnlyAtoms(Expr body) => body switch
            {
                Expr.Literal { Value: Atom } => true,
                Expr.Case decision => decision.Clauses.Count > 0 && decision.Clauses.All(row => OnlyAtoms(row.Body)),
                Expr.Call
                {
                    Function: AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit,
                    DynamicRemote: false, Arguments.Count: 1
                } fail => owner.ResolvesErlangBif(fail),
                _ => false
            };
        }

        private bool ProvesGroundPairList(FunctionDefinition producer)
        {
            if (owner.IsDeclaredNative((producer.Name, producer.Arity)) || ReadGroundPairColumns(producer) is not { } columns)
            {
                return false;
            }

            // Closing the cycle at the same list producer is sound: the
            // seed is nil, every step either conses or forwards its result,
            // and the exception branches have no other normal exit.
            foreach (var callee in columns.Select(row => row.Forward.Function).Distinct())
            {
                if (!localFunctions.TryGetValue((callee, 7), out var convert)
                    || ReadCheckedPairBounds(convert) is not { } checkedCall
                    || checkedCall.Target is not null || checkedCall.Skip.Function != producer.Name
                    || checkedCall.Limits.Any(limit => limit.Target is not null || limit.Continue.Function != producer.Name))
                {
                    return false;
                }
            }

            return true;
        }

        private ProjectedStateCall? ReadProjectedStateCall(Clause row)
        {
            if (row is not
                {
                    Guard: { } gate, Patterns: [
                        _, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable file, Erlang.Pattern.Variable format,
                        Erlang.Pattern.Variable options, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                _, _, _, _, Expr.RecordAccess { Value: Expr.Variable before } read
                            ]
                        } call,
                        Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, Erlang.Pattern.Variable result] }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable value, Right: Expr.Variable expected
                                    },
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable check,
                                        Right: Expr.RecordAccess { Value: Expr.Variable after } compare
                                    }
                                },
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable selected, Expr.Variable final] }
                            }
                        ]
                    } attempt
                } || !HasUnconditionalParameters(row)
                || owner.ReadRecordTest(gate) is not { Value: Expr.Variable tested } test || tested.Name != state.Name
                || test.Arity != read.Arity || test.Name.Name != read.Name || read.Index <= 0 || read.Index >= test.Arity
                || read.Arity != compare.Arity || read.Name != compare.Name || compare.Index <= 0 || compare.Index >= compare.Arity
                || !MatchesVariables(
                    call.Arguments.Take(4).ToArray(),
                    mode,
                    file,
                    format,
                    options
                )
                || value.Name != result.Name || expected.Name != options.Name || check.Name != flag.Name
                || before.Name != state.Name || after.Name != state.Name || final.Name != state.Name || selected.Name != options.Name)
            {
                return null;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadCaughtProduct(attempt, names) is not { } caught || !BindOnce(names, flag, result) || !ProvesAtomAndListProduct(call))
            {
                return null;
            }

            return new(
                test.Arity,
                test.Name,
                read.Index,
                call,
                compare.Index,
                tag,
                caught
            );
        }

        private (Expr.Call Prepare, Expr.Call Recur, Expr.Case Choice)? ReadStateInitRetry(FunctionDefinition function, bool checkPayload = false)
        {
            if (function.Clauses[0] is not
                {
                    Patterns: [
                        Erlang.Pattern.Variable peer, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable file,
                        Erlang.Pattern.Variable format, Erlang.Pattern.Variable options, Erlang.Pattern.Variable state
                    ],
                    Guard: Expr.Call list,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } call,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable accepted, Erlang.Pattern.Variable created
                                ]
                            }],
                            Body: Expr.Call { Module: null, DynamicRemote: false } recur
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom fail },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable code, Erlang.Pattern.Variable text] }
                                ]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                    Expr.Literal { Value: Atom error }, Expr.Tuple { Items: [Expr.Variable reason, Expr.Variable detail] }
                                ]
                            }
                        }
                        ]
                    } choice
                } || !IsListGuard(list, state.Name)
                || !DistinctBindings(
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state,
                    accepted,
                    created
                )
                || !DistinctBindings(
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state,
                    code,
                    text
                )
                || !MatchesVariables(
                    call.Arguments,
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state
                )
                || !MatchesVariables(
                    recur.Arguments,
                    peer,
                    mode,
                    file,
                    format,
                    accepted,
                    created
                )
                || function.Name != recur.Function || text.Name != detail.Name || reason.Name != code.Name || !fail.Equals(error)
                || !localFunctions.TryGetValue((call.Function, 6), out var target))
            {
                return null;
            }

            if (checkPayload)
            {
                if (ReadPreparedColumn(target) is not { } projected || !projected.Result.Equals(ok)
                    || !projected.Column.Catch.Result.Equals(fail))
                {
                    return null;
                }

                return (call, recur, choice);
            }

            if (ReadPreparedState(target) is not { } plan
                || !plan.Measured.Result.Equals(ok) || !plan.Plain.Result.Equals(ok)
                || !plan.Catch.Result.Equals(fail) || !IsError(plan.Invalid, fail) || !IsError(plan.Default, fail))
            {
                return null;
            }

            return (call, recur, choice);

            static bool IsError(Term term, Atom failure) =>
                term is TupleTerm { Items: [Atom tag, TupleTerm { Items.Count: 2 }] } && tag.Equals(failure);
        }

        private bool TryEmitProtectedStateRetry(FunctionDefinition function)
        {
            if (function.Arity != 6 || function.Clauses.Count < 4 || ReadConvertedState(function) is not { } fallback
                || ReadStateInitRetry(function) is not { } prefix)
            {
                return false;
            }

            var columns = new SortedDictionary<int, ProjectedStateCall>();
            Atom? status = null;
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (ReadProjectedStateCall(row) is not { } column || !columns.TryAdd(column.Width, column)
                    || status is not null && !status.Equals(column.TagResult))
                {
                    return false;
                }
                status = column.TagResult;
            }

            int joined = 0;
            var actions = columns.Values.Reverse().Select((item, index) =>
            {
                int start = Label();
                if (index == columns.Count - 1)
                {
                    joined = Label();
                }

                return (Branch: item, Label: start, Catch: Label());
            }).ToArray();
            int propagate = Label();
            int convert = Label();
            int invalid = Label();
            int[] failures = actions.Select(_ => Label()).ToArray();
            EmitStateRetryPrefix(prefix, invalid, false);
            owner.EmitTupleArityDispatch(convert, actions.Reverse().Select(item => (item.Branch.Width, item.Label)).ToArray(), 5);
            for (int i = 0; i < actions.Length; i++)
            {
                var (row, label, handler) = actions[i];
                int fail = failures[i];
                Mark(label);
                owner.EmitTuplePart(5, 0, 6);
                owner.EmitAtomTest(6, row.Tag.Name, convert);
                owner.EmitTuplePart(5, row.Argument, 0);
                EmitFrameAllocation(6, 3);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(4, 1);
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, handler);
                for (int j = 1; j < 5; j++)
                {
                    owner.Op(Swap, XRegisterTag, (j + 1) % 5);
                    owner.Operand(XRegisterTag, j);
                }
                EmitBranchCall(row.Call, location);
                owner.Op(TryEnd, YRegisterTag, 2);
                owner.EmitTuplePart(0, 1, 1);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(1, ProperListTypeBits);
                owner.Operand(YRegisterTag, 1);
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedRecordField(0, row.Compare, 2);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(1, AtomTypeBits);
                owner.Operand(XRegisterTag, 2);
                if (i != actions.Length - 1)
                {
                    JumpTo(joined);
                }
                else
                {
                    Mark(joined);
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(row.TagResult);
                    owner.Operand(YRegisterTag, 1);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(3);
                }

                EmitCaughtProduct(
                    row.Catch,
                    handler,
                    3,
                    propagate
                );
            }

            EmitPropagatedCatch(propagate);
            Mark(convert);
            EmitConvertedState(fallback);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(prefix.Choice));
            for (int i = 0; i < actions.Length; i++)
            {
                Mark(failures[i]);
                owner.EmitLine(CallLocation(actions[i].Branch.Call, location));
                owner.Op(TryCaseEnd, XRegisterTag, 0);
            }

            return true;
        }

        private void EmitStateRetryPrefix(
            (Expr.Call Prepare, Expr.Call Recur, Expr.Case Choice) prefix, int invalid, bool checkPayload
        )
        {
            int enter = Label();
            int identity = Label();
            int states = Label();
            owner.Op(IsList, LabelTag, states);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 4);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 3 - i);
            }

            var at = EmitBranchCall(prefix.Prepare, location);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, invalid);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, identity);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, enter);
            Mark(enter);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 2, 5);
            for (int i = 3; i >= 0; i--)
            {
                ReloadOutgoingY(3 - i, i);
            }
            EmitPreparedFrameTail(new EntryCall(
                prefix.Recur,
                null,
                [],
                []
            ), at, 4);
            Mark(identity);
            if (checkPayload)
            {
                owner.EmitTuplePart(0, 1, 1);
                EmitTupleArityGuard(1, 2, invalid);
            }
            owner.EmitFrameReturn(4);

            Mark(states);
        }

        private bool HasClosedListColumn(Expr.Call call, int index)
        {
            if (!HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, call.Arguments.Count)].Clauses is not [
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                            .., Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call producer }, Expr.Tuple tuple
                        ]
                        }
                    }
                ]
                || index >= tuple.Items.Count || tuple.Items[index] is not Expr.Variable value
                || value.Name != result.Name || !HasOrdinaryClosedTryTarget(producer))
            {
                return false;
            }

            return ProvesGroundPairList(localFunctions[(producer.Function, producer.Arguments.Count)]);
        }

        private sealed record ProtectedColumn(
            Expr.Call Protect,
            CaughtProduct Catch,
            Clause Success,
            Erlang.Pattern.Variable[] Fields,
            Erlang.Pattern.Variable[] Inputs,
            HashSet<string> Scope
        );

        private ProtectedColumn? ReadProtectedColumn(Clause row)
        {
            if (row is not
                {
                    Patterns.Count: >= 3,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call call,
                        Clauses: [{ Patterns: [Erlang.Pattern.Tuple tuple] } success],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var stack
                            ]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable error] }
                            }]
                    }
                }
                || !HasUnconditionalParameters(row) || !HasOrdinaryClosedTryTarget(call)
                || !IsEffectWildcard(stack) || error.Name != reason.Name || tuple.Items.Count < 2
                || tuple.Items.Count >= FirstReservedXRegister || !HasFixedTupleCallResult(call, tuple.Items.Count))
            {
                return null;
            }

            var inputs = row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            var fields = tuple.Items.OfType<Erlang.Pattern.Variable>().ToArray();
            var scope = inputs.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            if (inputs.Length != row.Patterns.Count || fields.Length != tuple.Items.Count
                || !MatchesVariables(call.Arguments, inputs[1..]) || IsWildcard(reason) || scope.Contains(reason.Name)
                || !BindOnce(scope, fields))
            {
                return null;
            }

            return new(
                call,
                new(kind, tag),
                success,
                fields,
                inputs,
                scope
            );
        }

        private sealed record StateColumn(
            ProtectedColumn Column,
            int Saved,
            int Selected,
            Expr.Call Compute,
            Atom Result,
            BuiltStateOperand[] Operands
        );

        private StateColumn? ReadPreparedColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: Expr.Call guard } first]
                || ReadProtectedColumn(first) is not
                {
                    Success:
                    {
                        Guard: null,
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: Expr.RecordConstruction { Wildcard: null } record },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable selected, Expr.Variable returned] }
                            ]
                        }
                    }
                } input
                || !IsListGuard(guard, input.Inputs[^1].Name) || !BindOnce(input.Scope, state) || state.Name != returned.Name)
            {
                return null;
            }

            int selectedIndex = Array.FindIndex(input.Fields, f => f.Name == selected.Name);
            if (selectedIndex < 0)
            {
                return null;
            }

            var operands = new List<BuiltStateOperand>();
            Expr.Call? compute = null;
            int saved = -1;
            foreach (var item in RecordExpressions.Create(record).Items)
            {
                if (item is Expr.Variable variable)
                {
                    int field = Array.FindIndex(input.Fields, f => f.Name == variable.Name);
                    if (field == selectedIndex)
                    {
                        operands.Add(new(YRegisterTag, 2));
                    }
                    else if (field >= 0)
                    {
                        operands.Add(new(XRegisterTag, field + (field < selectedIndex ? 1 : 0)));
                    }
                    else
                    {
                        int parameter = Array.FindIndex(input.Inputs, arg => arg.Name == variable.Name);
                        if (parameter < 0 || IsWildcard(input.Inputs[parameter]) || saved >= 0 && saved != parameter)
                        {
                            return null;
                        }
                        saved = parameter;
                        operands.Add(new(YRegisterTag, 1));
                    }
                }
                else if (item is Expr.Call call && compute is null && MatchesVariables(call.Arguments, input.Fields[selectedIndex])
                    && TryResolveOrdinaryCallTarget(call, out var module))
                {
                    compute = call with { Module = module };
                    operands.Add(new(XRegisterTag, 0));
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var literal))
                {
                    operands.Add(new(0, 0, literal));
                }
                else
                {
                    return null;
                }
            }

            return saved < 0 || compute is null ? null : new(
                input,
                saved,
                selectedIndex,
                compute,
                result,
                operands.ToArray()
            );
        }

        private BeamSourceLocation EmitColumnTry(ProtectedColumn plan, int handler, bool capture)
        {
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            for (int i = 1; i < plan.Inputs.Length; i++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    i - 1
                );
            }
            var at = EmitBranchCall(plan.Protect, location);
            if (capture)
            {
                SaveOutgoingX(0, 0);
            }
            owner.Op(TryEnd, YRegisterTag, 2);

            return at;
        }

        private void EmitColumnCatch(CaughtProduct caught, int handler)
        {
            int propagate = Label();
            Mark(handler);
            EmitCaughtClass(2, caught.Class, propagate);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(caught.Result, 1);
            owner.EmitFrameReturn(3);
            EmitPropagatedCatch(propagate);
        }

        private bool TryEmitPreparedColumn(FunctionDefinition function, int failure)
        {
            if (ReadPreparedColumn(function) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, function.Arity - 1);
            EmitFrameAllocation(function.Arity, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(plan.Saved, 1);
            var at = EmitColumnTry(plan.Column, handler, true);
            EmitRangeProjection(0, plan.Selected, 2);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(plan.Compute, at);
            EmitOwnedRecordHeap(plan.Operands.Length + 5, 1);
            for (int field = 0, register = 1; field < plan.Column.Fields.Length; field++)
            {
                if (field != plan.Selected)
                {
                    owner.EmitTuplePart(
                        0,
                        field,
                        register++,
                        YRegisterTag
                    );
                }
            }
            owner.EmitTupleHeader(XRegisterTag, plan.Operands.Length);
            foreach (var item in plan.Operands)
            {
                if (item.Value is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(item.Tag, item.Register);
                }
            }
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Result);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            EmitColumnCatch(plan.Column.Catch, handler);

            return true;
        }

        private bool TryEmitCheckedColumnRetry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 6
                || function.Clauses is not [_, { Guard: { } guard } row, _]
                || ReadConvertedState(function) is not { } fallback || ReadStateInitRetry(function, true) is not { } prefix
                || ReadProtectedColumn(row) is not
                {
                    Success:
                    {
                        Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable field, Right: Expr.Variable prior },
                        Body: Expr.Call finish
                    }
                } plan
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable state } shape
                || state.Name != plan.Inputs[^1].Name || prior.Name != plan.Inputs[^2].Name
                || !MatchesVariables(finish.Arguments, plan.Inputs[^1]) || !HasOrdinaryClosedTryTarget(finish))
            {
                return false;
            }

            int index = Array.FindIndex(plan.Fields, f => f.Name == field.Name);
            if (index < 0 || !HasClosedListColumn(plan.Protect, index))
            {
                return false;
            }

            int invalid = Label();
            int convert = Label();
            int handler = Label();
            int failed = Label();
            EmitStateRetryPrefix(prefix, invalid, true);
            owner.EmitRecordTest(
                convert,
                XRegisterTag,
                5,
                shape.Name,
                shape.Arity
            );
            EmitFrameAllocation(6, 3);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(4, 1);
            var at = EmitColumnTry(plan, handler, false);
            owner.EmitTuplePart(0, index, 1);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                null,
                [],
                []
            ), at, 3);
            EmitColumnCatch(plan.Catch, handler);
            Mark(convert);
            EmitConvertedState(fallback);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(prefix.Choice));
            Mark(failed);
            owner.EmitLine(CallLocation(plan.Protect, location));
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
