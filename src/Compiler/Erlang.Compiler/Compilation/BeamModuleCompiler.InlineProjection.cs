using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record InlineAtomProjection(
            SortedDictionary<Atom, Integer> Values,
            Expr.Call Failure,
            long Minimum,
            long Maximum
        );

        private InlineAtomProjection? ReadInlineAtomProjection(Expr expression, string source)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Tuple { Items: [Expr.Variable input] }, Clauses.Count: >= 4
                } choice || input.Name != source || choice.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var wildcard],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable bad] } fail
                } || !IsEffectWildcard(wildcard) || bad.Name != source
                || !localFunctions.TryGetValue((fail.Function, 1), out var stub) || !stub.IsInlineFailure
                || !entries.ContainsKey((fail.Function, 1)))
            {
                return null;
            }

            var values = new SortedDictionary<Atom, Integer>(AtomDispatchOrder);
            foreach (var branch in choice.Clauses.SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }] }]
                    } || !AttributeLiteral.TryNormalizeConstant(branch.Body, out var term)
                    || term is not Integer integer || integer.Value < long.MinValue || integer.Value > long.MaxValue
                    || !values.TryAdd(key, integer))
                {
                    return null;
                }
            }

            return new(
                values,
                fail,
                values.Values.Min(number => (long)number.Value),
                values.Values.Max(number => (long)number.Value)
            );
        }

        private (int[] Labels, int Join) AllocateAtomProjection(InlineAtomProjection plan) =>
            (plan.Values.Select(_ => Label()).ToArray(), Label());

        private void EmitAtomProjection(
            InlineAtomProjection plan,
            (int[] Labels, int Join) blocks,
            int input,
            int reject,
            int tag,
            int destination
        )
        {
            var arms = plan.Values.Reverse().Select((pair, index) => (pair.Key, pair.Value, Target: blocks.Labels[index])).ToArray();
            EmitAtomMatrixSelection(input, reject, arms.Reverse().Select(arm => (arm.Key, arm.Target)));
            foreach (var (_, value, label) in arms)
            {
                Mark(label);
                owner.EmitConstant(value, destination, tag);
                if (label != blocks.Labels[^1])
                {
                    JumpTo(blocks.Join);
                }
            }
            Mark(blocks.Join);
        }

        private void EmitAtomProjectionFailure(
            InlineAtomProjection plan,
            int label,
            int register,
            int frame
        )
        {
            Mark(label);
            owner.MoveToX0(XRegisterTag, register);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entries[(plan.Failure.Function, 1)]);
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        private (InlineAtomProjection Projection, Expr.Call Apply, Term Result)? ReadProjectedEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable source],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable capture, Value: var transform },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable items, Expr.Variable saved]
                        } apply,
                        Expr.Literal result
                    ]
                    }
                }
            ] || !DistinctBindings(list, source, capture) || items.Name != list.Name || saved.Name != capture.Name
                || !localFunctions.TryGetValue((apply.Function, 2), out var helper) || !helper.IsRecursiveListMapper
                || ReadInlineAtomProjection(transform, source.Name) is not { } plan)
            {
                return null;
            }

            return (plan, apply, result.Value);
        }

        private bool TryEmitInlineProjectedEffect(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadProjectedEffect(function) is not { } flow)
            {
                return false;
            }

            var blocks = AllocateAtomProjection(flow.Projection);
            int reject = Label();
            EmitFrameAllocation(2, 0);
            EmitAtomProjection(
                flow.Projection,
                blocks,
                1,
                reject,
                XRegisterTag,
                1
            );
            EmitBranchCall(flow.Apply, location);
            owner.EmitConstant(flow.Result, 0);
            owner.EmitFrameReturn(0);
            EmitAtomProjectionFailure(
                flow.Projection,
                reject,
                1,
                0
            );

            return true;
        }

        private (long Minimum, long Maximum)? CapturedIntegerProjection(FunctionDefinition helper, Expr.Call recur)
        {
            long minimum = long.MaxValue;
            long maximum = long.MinValue;
            if (!HasOnlyLocalCalls(
                helper,
                2,
                (caller, invoke) =>
            {
                if (caller.Name == helper.Name && caller.Arity == 2)
                {
                    return ReferenceEquals(invoke, recur);
                }
                if (ReadProjectedEffect(caller) is not { } plan || !ReferenceEquals(plan.Apply, invoke))
                {
                    return false;
                }

                minimum = Math.Min(minimum, plan.Projection.Minimum);
                maximum = Math.Max(maximum, plan.Projection.Maximum);

                return true;
            }
            ) || minimum > maximum)
            {
                return null;
            }

            return (minimum, maximum);
        }

        private bool TryEmitCapturedPairEffect(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || !function.IsRecursiveListMapper
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable capture
                        ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable key] }, var second]
                        } action,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Variable again] } recur
                        ]
                    }
                },
                { Guard: null, Patterns: [var empty, var ignored], Body: Expr.Literal { Value: Nil } },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, var unused],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable invalidInput
                            ]
                        }]
                    }
                }
                ] || !IsEmptyListPattern(empty) || !IsEffectWildcard(ignored) || !IsEffectWildcard(unused)
                || !DistinctBindings(head, tail, capture) || bad.Name != invalidInput.Name || IsWildcard(bad)
                || head.Name != key.Name || rest.Name != tail.Name || again.Name != capture.Name || recur.Function != function.Name
                || !TryResolveOrdinaryCallTarget(action, out var module))
            {
                return false;
            }

            (long Minimum, long Maximum)? range = null;
            if (second is not Expr.Variable direct || direct.Name != capture.Name)
            {
                if (second is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable input, Right: Expr.Literal { Value: Integer }
                    } || input.Name != capture.Name || (range = CapturedIntegerProjection(function, recur)) is null)
                {
                    return false;
                }
            }

            int nil = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, nil);
            EmitFrameAllocation(2, 2, range is null ? 3 : 0);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var previous = location;
            if (range is { } bounds && second is Expr.Binary { Right: Expr.Literal amount } op)
            {
                owner.EmitArithmeticLine(op.SourceLine, ref previous);
                EmitCheckedArithmetic(op.Operator, 2);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    bounds.Minimum,
                    bounds.Maximum
                );
                owner.LiteralOperand(amount.Value);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(3, 2);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            previous = EmitBranchCall(action with { Module = module }, previous);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entries[(function.Name, 2)]);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitMappingEnd(nil, invalid, previous != location ? location : null);

            return true;
        }

        private bool TryEmitInitializedPairWrite(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable handle, Erlang.Pattern.Literal { Value: Atom fixedKey }, Erlang.Pattern.Variable payload
                    ], Body: var direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable key, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value, Value: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable temp,
                                    Value: Expr.Call
                                    {
                                        DynamicRemote: false, Arguments: [Expr.Literal lookup, Expr.Variable map]
                                    } field
                                },
                            var selection
                        ]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom ok },
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Call { Arguments: [Expr.Variable input] } project] },
                                Expr.Variable transformed
                            ]
                            } store
                        } check,
                        ..
                    ]
                    } sequence
                }
            ] || !DistinctBindings(handle, payload) || !DistinctBindings(
                table,
                key,
                data,
                temp,
                value
            )
                || map.Name != data.Name || key.Name != input.Name || transformed.Name != value.Name
                || !(field is { Module: MapModuleNames.Module, Function: MapModuleNames.Get } && owner.CoreMapCallsEnabled
                    || field.Function == AutoImportNames.MapGet && owner.ResolvesErlangBif(field))
                || ReadInlineAtomProjection(selection, temp.Name) is not { } plan
                || !TryResolveOrdinaryCallTarget(project, out var transform)
                || !TryResolveOrdinaryCallTarget(store, out var action))
            {
                return false;
            }

            var continuation = sequence.Items.Skip(2).ToArray();
            var branch = direct as Expr.Sequence;
            var initial = branch is null ? direct : branch.Items.FirstOrDefault();
            var finish = continuation is [_, var penultimate, Expr.Literal] ? penultimate : continuation.LastOrDefault();
            if (initial is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable destination, Expr.Tuple { Items: [Expr.Call { Arguments: [Expr.Literal first] } begin, Expr.Variable record] }
                ]
                } write || destination.Name != handle.Name || !fixedKey.Equals(first.Value) || record.Name != payload.Name
                || !TryResolveOrdinaryCallTarget(begin, out var firstTransform)
                || !TryResolveOrdinaryCallTarget(write, out var firstWrite)
                || finish is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable target, Expr.Tuple { Items: [Expr.Call { Arguments: [Expr.Variable selector] } last, Expr.Variable body] }
                ]
                } insert || target.Name != table.Name || selector.Name != key.Name || body.Name != data.Name
                || !TryResolveOrdinaryCallTarget(last, out var lastTransform)
                || !TryResolveOrdinaryCallTarget(insert, out var lastWrite)
                || branch is not null && branch.Items is not [_, Expr.Literal]
                || continuation.Length == 0)
            {
                return false;
            }

            (Atom Flag, EntryCall Produce, Expr.Call Apply)? traverse = null;
            if (continuation.Length > 1)
            {
                if (continuation is not [
                    Expr.Case
                    {
                        Value: Expr.Variable state,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom flag }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Call produce, Expr.Variable capture]
                                } apply,
                                    Expr.Literal
                                ]
                            }
                        },
                        { Guard: null, Patterns: [var skip], Body: Expr.Literal }
                        ]
                    },
                    _, Expr.Literal
                ] || !IsEffectWildcard(skip) || state.Name != key.Name || capture.Name != value.Name
                    || ReadEntryCall(produce, []) is not { } source || !entries.ContainsKey((apply.Function, 2)))
                {
                    return false;
                }

                traverse = (flag, source, apply);
            }

            int other = Label();
            var blocks = AllocateAtomProjection(plan);
            int done = traverse is null ? 0 : Label();
            int reject = Label();
            int failed = Label();
            owner.EmitAtomTest(1, fixedKey.Name, other);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(fixedKey, 0);
            Write(
                begin with { Module = firstTransform },
                write with { Module = firstWrite },
                branch?.Items[^1] as Expr.Literal,
                location
            );

            Mark(other);
            owner.EmitCallLine(field, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            owner.LiteralOperand(lookup.Value);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            EmitGeneralFrame(4, 3, 4);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            EmitAtomProjection(
                plan,
                blocks,
                3,
                reject,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            var previous = EmitBranchCall(project with { Module = transform }, CallLocation(field, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            if (traverse is null)
            {
                EmitRangeTrim(1, 3);
            }

            previous = EmitBranchCall(store with { Module = action }, previous);
            owner.EmitAtomTest(0, ok.Name, failed);
            if (traverse is { } scan)
            {
                owner.Op(ExactEqualTest, LabelTag, done);
                owner.Operand(YRegisterTag, 2);
                owner.LiteralOperand(scan.Flag);
                EmitEntryCall(scan.Produce, previous);
                ReloadOutgoingY(0, 1);
                EmitFrameInitialization(0, 1);
                previous = EmitBranchCall(scan.Apply, CallLocation(scan.Produce.Call, previous));
                Mark(done);
            }

            int remove = traverse is null ? 1 : 2;
            ReloadOutgoingY(remove, 0);
            owner.MoveRegister(
                YRegisterTag,
                remove - 1,
                YRegisterTag,
                remove
            );
            EmitRangeTrim(remove, 2);
            Write(
                last with { Module = lastTransform },
                insert with { Module = lastWrite },
                continuation[^1] as Expr.Literal,
                previous
            );
            EmitAtomProjectionFailure(
                plan,
                reject,
                3,
                4
            );
            EmitBinaryDetailBadMatch(failed, check, store);

            return true;

            void Write(
                Expr.Call get,
                Expr.Call put,
                Expr.Literal? result,
                BeamSourceLocation at
            )
            {
                at = EmitBranchCall(get, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                ReloadOutgoingY(1, 0);
                if (result is null)
                {
                    EmitPreparedFrameTail(new EntryCall(
                        put,
                        put.Module,
                        [],
                        []
                    ), at, 2);
                }
                else
                {
                    EmitRangeTrim(2, 0);
                    EmitBranchCall(put, at);
                    owner.EmitConstant(result.Value, 0);
                    owner.EmitFrameReturn(0);
                }
            }
        }
    }
}
