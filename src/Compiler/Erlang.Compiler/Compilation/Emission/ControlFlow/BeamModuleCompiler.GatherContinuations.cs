using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsGatheredMapPair(Expr.Call collect)
        {
            if (collect.Arguments.Count != 4 || !HasOrdinaryClosedTryTarget(collect)
                || !AttributeLiteral.TryNormalizeConstant(collect.Arguments[3], out var seed) || seed is not MapTerm
                || localFunctions[(collect.Function, 4)].Clauses is not [
                { Patterns: [_, _, _, Erlang.Pattern.Variable initial], Body: Expr.Tuple { Items: [_, Expr.Variable unchanged] } },
                {
                    Patterns: [_, _, _, Erlang.Pattern.Variable current],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                            {
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result,
                                        Value: Expr.Call
                                        {
                                            Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.FoldLeft,
                                            Arguments: [Expr.FunctionReference { Arity: 2 } callback, Expr.Variable input, _]
                                        }
                                    },
                                Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [_, _, _, Expr.Variable next]
                                    } recurse
                            ]
                                }
                            }
                        ]
                    }
                }
                ] || initial.Name != unchanged.Name || current.Name != input.Name || result.Name != next.Name
                || recurse.Function != collect.Function || !localFunctions.TryGetValue((callback.Name, 2), out var reducer)
                || owner.IsDeclaredNative((callback.Name, 2)))
            {
                return false;
            }

            // The result is a map for the empty fold, every completed update
            // and the only recursive edge. Rejections do not reach the join.
            return reducer.Clauses.Count > 0 && reducer.Clauses.All(row =>
                row.Body is Expr.Map or Expr.Sequence { Items: [.., Expr.Map] });
        }

        private bool TryEmitGatherContinuation(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (3 or 4)
                || function.Clauses is not [
                { Guard: null, Patterns: [_, Erlang.Pattern.Literal stop, ..] end, Body: var disabled },
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable count, .., Erlang.Pattern.Variable token] args } row
                ] || !IndependentVariables(end.Take(1).Concat(end.Skip(2))) || !IndependentVariables(args)
                || !DistinctBindings(args.Cast<Erlang.Pattern.Variable>().ToArray())
                || !AttributeLiteral.TryNormalizeConstant(disabled, out var empty)
                || !HasReferenceSeed(function, function.Arity - 1, function.Arity == 4 ? 2 : null))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            if (function.Arity == 3 && row is
                {
                    Guard: null,
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal status, Expr.Tuple
                        {
                            Items: [
                        Expr.Variable returned, Expr.Call { Arguments: [Expr.Variable length, Expr.Variable key, var seed] } gather
                    ]
                        }]
                    }
                } && returned.Name == input.Name && length.Name == count.Name && key.Name == token.Name
                && AttributeLiteral.TryNormalizeConstant(seed, out var initial) && HasOrdinaryClosedTryTarget(gather))
            {
                EmitGuard();
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                owner.EmitOrderedTailMoves([(0, 1), (1, 2)], [(2, initial)]);
                EmitBranchCall(gather, location);
                EmitOwnedRecordHeap(6, 1);
                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                EmitPair(status.Value, 2);

                return true;
            }

            if (function.Arity != 4 || args[2] is not Erlang.Pattern.Variable flags
                || row is not
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable tested, Right: Expr.Literal lower },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable total, Erlang.Pattern.Variable data] },
                            Value: Expr.Call { Arguments: [Expr.Variable size, Expr.Variable reference, var first, var second] } collect
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactNotEqual,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable option, Right: var maskExpression
                                    } bit,
                                    Right: Expr.Literal compare
                                }
                            } decision
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal reply, Expr.Tuple
                            {
                                Items: [
                            Expr.Variable start, Expr.Variable sum, Expr.Variable value
                        ]
                            }]
                        }
                    ]
                    }
                } || !DistinctBindings(
                    input,
                    count,
                    flags,
                    token,
                    total,
                    data,
                    result
                )
                || tested.Name != count.Name || size.Name != count.Name || reference.Name != token.Name
                || !AttributeLiteral.TryNormalizeConstant(first, out var a) || !AttributeLiteral.TryNormalizeConstant(second, out var b)
                || !IsGatheredMapPair(collect) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Call convert || !MatchesVariables(convert.Arguments, data)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || no is not Expr.Variable same || same.Name != data.Name || option.Name != flags.Name
                || ReadShiftedNatural(maskExpression) is not { } mask || mask.Value < 0 || mask.Value > int.MaxValue || start.Name != input.Name || sum.Name != total.Name || result.Name != value.Name)
            {
                return false;
            }

            EmitGuard();
            int transform = Label();
            int join = Label();
            int failure = Label();
            owner.Op(IsLess, LabelTag, failure);
            owner.LiteralOperand(lower.Value);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitOrderedTailMoves([(0, 1), (1, 3)], [(2, a), (3, b)]);
            var at = EmitBranchCall(collect, location);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            EmitRangeProjection(0, 0, 0);
            owner.EmitArithmeticLine(bit.SourceLine, ref at);
            EmitCheckedArithmetic(bit.Operator, 1);
            owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(mask);
            owner.Operand(XRegisterTag, 1);
            EmitRangeProjection(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, transform);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                (long)mask.Value
            );
            owner.LiteralOperand(compare.Value);
            ReloadOutgoingY(1, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(transform);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(convert with { Module = module }, at);
            Mark(join);
            EmitOwnedRecordHeap(7, 1);
            EmitPair(reply.Value, 3);
            Mark(failure);
            owner.Op(ReceiveMarkerClear, XRegisterTag, 3);
            owner.Op(Jump, LabelTag, info);

            return true;

            void EmitGuard()
            {
                int proceed = Label();
                owner.Op(ExactEqualTest, LabelTag, proceed);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(stop.Value);
                owner.Op(ReceiveMarkerClear, XRegisterTag, function.Arity - 1);
                owner.EmitConstant(empty, 0);
                owner.instructions.WriteByte(Return);
                Mark(proceed);
            }

            void EmitPair(Term prefix, int frame)
            {
                owner.EmitTupleHeader(XRegisterTag, frame);
                owner.Operand(YRegisterTag, frame - 1);
                if (frame > 2)
                {
                    owner.Operand(YRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(prefix);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private bool TryEmitGatheredMapKeys(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Call
                        {
                            Function: AutoImportNames.Registered, DynamicRemote: false, Arguments.Count: 0
                        } registered,
                        Expr.Variable value
                    ]
                    } consumer
                }
            ] && !IsWildcard(input) && input.Name == value.Name && owner.ResolvesErlangBif(registered)
                && TryResolveOrdinaryCallTarget(consumer, out var destination))
            {
                EmitBranchFrame(1, 0);
                Call(ErlangModuleNames.Module, registered.Function, 0);
                ReloadOutgoingY(0, 1);
                EmitPreparedFrameTail(new EntryCall(
                    consumer,
                    destination,
                    [],
                    []
                ), location, 1);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable prior
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call lookup },
                        Expr.Case
                        {
                            Value: Expr.Variable current, Clauses: [
                            {
                                Guard: null, Patterns: [MapPattern
                                {
                                    Fields: [
                                        { Key: Expr.Variable query, Value: Erlang.Pattern.Variable found }
                                    ]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable removed,
                                        Value: Expr.Call { Module: MapModuleNames.Module, Function: MapModuleNames.Remove, DynamicRemote: false } erase
                                    },
                                        Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [
                                            Expr.Variable rest,
                                            Expr.Map
                                        {
                                            Base: Expr.Variable basis, Fields: [
                                                { Key: Expr.Variable replacement, Value: Expr.Variable carried, Exact: false }
                                            ]
                                        }
                                        ]
                                    } next
                                    ]
                                }
                            },
                            { Guard: null, Patterns: [MapPattern { Fields.Count: 0 }], Body: Expr.Call { Module: null, DynamicRemote: false } skip }
                            ]
                        }
                    ]
                    }
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable state], Body: Expr.Variable returned }
            ] || !IsEmptyListPattern(empty) || IsWildcard(state) || state.Name != returned.Name
                || !DistinctBindings(
                    head,
                    tail,
                    prior,
                    key,
                    found,
                    removed
                ) || !MatchesVariables(lookup.Arguments, head)
                || !TryResolveOrdinaryCallTarget(lookup, out var target) || current.Name != prior.Name || query.Name != key.Name
                || !MatchesVariables(erase.Arguments, key, prior) || rest.Name != tail.Name || basis.Name != removed.Name
                || replacement.Name != head.Name || carried.Name != found.Name || next.Function != function.Name
                || skip.Function != function.Name || !MatchesVariables(skip.Arguments, tail, prior)
                || !HasGatheredMapInput(function, next, skip))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int missing = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            var previous = EmitBranchCall(lookup with { Module = target }, location);
            EmitVariableMapProjection(
                missing,
                YRegisterTag,
                3,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(1, 3);
            var selected = EmitBranchCall(erase, previous);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                1,
                destination: 1
            );
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), selected, 3);
            Mark(missing);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                skip,
                null,
                [],
                []
            ), previous, 4);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool HasGatheredMapInput(FunctionDefinition function, Expr.Call next, Expr.Call skip)
        {
            bool initial = false;
            bool valid = HasOnlyLocalCalls(
                function,
                2,
                (wrapper, call) =>
            {
                if (ReferenceEquals(call, next) || ReferenceEquals(call, skip))
                {
                    return true;
                }

                if (wrapper.Clauses is not [{ Patterns: [Erlang.Pattern.Variable key], Body: Expr.Call body }]
                    || !ReferenceEquals(call, body) || call.Arguments[1] is not Expr.Variable arg || arg.Name != key.Name
                    || owner.IsDeclaredNative((wrapper.Name, 1)))
                {
                    return false;
                }

                initial = true;

                return HasOnlyLocalCalls(
                    wrapper,
                    1,
                    (source, site) =>
                    site.Arguments is [Expr.Variable input] && source.Clauses.Any(row =>
                        row.Body is Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable mapped] },
                                Value: Expr.Call gather
                            }, ..
                        ]
                        } steps && mapped.Name == input.Name && HasUnshadowedInvocation(row, site) && IsGatheredMapPair(gather)
                        && steps.Items.Skip(1).Any(step => LocalFunctionEntries.Walk(step).Any(part => ReferenceEquals(part, site))))
                );
            }
            );

            return valid && initial;
        }

        private void EmitVariableMapProjection(
            int failure,
            int inputTag,
            int input,
            int keyTag,
            int key,
            int resultTag,
            int result
        )
        {
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(input, MapTypeBits, registerTag: inputTag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(keyTag, key);
            owner.Operand(resultTag, result);
        }
    }
}
