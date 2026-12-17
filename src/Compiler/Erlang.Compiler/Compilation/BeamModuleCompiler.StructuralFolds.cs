using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStructuralFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitInlineListRows(function) || TryEmitKnownProjectedRows(function) || TryEmitRecordFoldFinish(function) || TryEmitFilterAndMapRows(function),
                2 => TryEmitKeyedPipeline(function) || TryEmitConstantFunctionFold(function) || TryEmitProjectedStateFold(function) || TryEmitPairCaseFold(function),
                3 => TryEmitFilteredProjection(function) || TryEmitAppendChunks(function) || TryEmitOptionalRowPipeline(function) || TryEmitOwnedCounterFold(function) || TryEmitProtectedRecordFold(function) || TryEmitStateRecordFold(function) || TryEmitMapValueFold(function),
                _ => false
            };
        }

        // Backward demands over local, non-escaping function parameters and normal returns.
        // Re-entering an identical equation closes only that edge; every other entry and
        // every alternative must independently satisfy the same demand. An unseeded
        // cycle cannot optimize a function.
        private abstract record ShapeDemand;

        private sealed record RequiredTuple(
            int Width,
            Atom? Tag = null,
            int Field = -1,
            ShapeDemand? Nested = null
        ) : ShapeDemand;

        private sealed record RequiredList(ShapeDemand? Item = null) : ShapeDemand;

        private sealed record RequiredMap(ShapeDemand Value) : ShapeDemand;

        private sealed record MapShape : ShapeDemand;

        // beam_ssa_type:argument_type limits the concrete type before
        // passing it to another function. At depth zero the tuple has no
        // exact width, the map has unknown values and the list has unknown
        // elements. Do not hash a growing recursive demand before this test.
        private const int MaximumArgumentTypeDepth = 4;

        private static bool FitsArgumentType(ShapeDemand need)
        {
            for (int remaining = MaximumArgumentTypeDepth; ; remaining--)
            {
                if (need is AnyProjection or MapShape)
                {
                    return true;
                }

                if (remaining == 0)
                {
                    return need is RequiredList { Item: null or AnyProjection } or RequiredMap { Value: AnyProjection };
                }

                ShapeDemand? inner = need switch
                {
                    RequiredTuple tuple => tuple.Nested,
                    RequiredList list => list.Item,
                    RequiredMap map => map.Value,
                    _ => null
                };
                if (inner is null)
                {
                    return true;
                }

                need = inner;
            }
        }

        private bool ProvesStructuralValue(FunctionDefinition root, int argument, ShapeDemand demand)
        {
            var proved = new HashSet<(string Name, int Arity, int Argument, ShapeDemand Demand)>();
            bool witnessed = false;

            return Follow(
                root,
                argument,
                demand,
                0
            ) && witnessed;

            bool Follow(
                FunctionDefinition target,
                int slot,
                ShapeDemand need,
                int depth
            )
            {
                if (depth > localFunctions.Count * 4 + 4 || owner.IsDeclaredNative((target.Name, target.Arity))
                    || slot >= 0 && !FitsArgumentType(need))
                {
                    return false;
                }
                if (!proved.Add((target.Name, target.Arity, slot, need)))
                {
                    return true;
                }
                if (slot < 0)
                {
                    // Extracted comprehensions are calls by this point. Recover the
                    // original generator solely for a demand on its result spine.
                    if (need is RequiredList && target.Clauses is [{ Body: Expr.Call { Module: null, DynamicRemote: false } }]
                        && owner.SourceModule?.DeclaredFunctions
                        .FirstOrDefault(f => f.Name == target.Name && f.Arity == target.Arity) is
                        { Clauses: [{ Body: Expr.ListComprehension }] } original)
                    {
                        target = original;
                    }

                    return target.Clauses.Count != 0 && target.Clauses.All(c => Check(
                        target,
                        c,
                        c.Body,
                        need,
                        depth + 1
                    ));
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                    caller.Clauses.Any(c => HasUnshadowedInvocation(c, call)
                        && Check(
                            caller,
                            c,
                            call.Arguments[slot],
                            need,
                            depth + 1
                        ))
                );
            }

            bool Witness()
            {
                witnessed = true;

                return true;
            }

            bool Check(
                FunctionDefinition current,
                Clause clause,
                Expr value,
                ShapeDemand need,
                int depth
            )
            {
                if (need is AnyProjection)
                {
                    return Witness();
                }

                // A successful update establishes map shape without saying
                // anything about the keys or their associated value types.
                if (need is MapShape && value is Expr.Map or Expr.MapComprehension
                    or Expr.Literal { Value: MapTerm }
                    or Expr.Call { Module: MapModuleNames.Module, DynamicRemote: false, Function: MapModuleNames.FromKeys, Arguments.Count: 2 }
                    or Expr.Call { Module: MapModuleNames.Module, DynamicRemote: false, Function: MapModuleNames.FromList, Arguments.Count: 1 })
                {
                    return Witness();
                }

                if (need is MapShape or RequiredTuple { Nested: MapShape } && value is Expr.If branch)
                {
                    return branch.Clauses.Count != 0 && branch.Clauses.All(arm => Check(
                        current,
                        clause,
                        arm.Body,
                        need,
                        depth
                    ));
                }
                if (value is Expr.Sequence { Items: [.., var final] })
                {
                    return Check(
                        current,
                        clause,
                        final,
                        need,
                        depth
                    );
                }
                if (value is Expr.Case choice)
                {
                    return choice.Clauses.Count > 0 && choice.Clauses.All(arm => Check(
                        current,
                        clause,
                        arm.Body,
                        need,
                        depth
                    ));
                }
                if (value is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard)
                {
                    for (int index = 0; index < clause.Patterns.Count; ++index)
                    {
                        Pattern input = clause.Patterns[index];
                        if (input is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var inner))
                        {
                            if (name.Name == variable.Name)
                            {
                                return Follow(
                                    current,
                                    index,
                                    need,
                                    depth
                                );
                            }
                            input = inner;
                        }
                        if (FromPattern(input, variable.Name, need) is { } parent)
                        {
                            return Follow(
                                current,
                                index,
                                parent,
                                depth
                            );
                        }
                    }
                    if (clause.Body is Expr.Sequence body)
                    {
                        foreach (var item in body.Items)
                        {
                            if (LocalFunctionEntries.Walk(item).Any(expr => ReferenceEquals(expr, value)))
                            {
                                break;
                            }
                            if (item is Expr.Match binding && FromPattern(binding.Pattern, variable.Name, need) is { } parent)
                            {
                                return Check(
                                    current,
                                    clause,
                                    binding.Value,
                                    parent,
                                    depth
                                );
                            }
                        }
                    }

                    return false;
                }
                if (value is Expr.Call { DynamicRemote: false } call)
                {
                    if (call is { Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, Arguments.Count: 1 })
                    {
                        return true;
                    }
                    if (need is RequiredMap required && call is
                        { Module: MapModuleNames.Module, Function: MapModuleNames.FromList, Arguments: [var pairs] })
                    {
                        return Check(
                            current,
                            clause,
                            pairs,
                            new RequiredList(new RequiredTuple(
                                2,
                                null,
                                1,
                                required.Value
                            )),
                            depth
                        );
                    }

                    if (call is { Function: AutoImportNames.MapGet, Arguments: [_, var mapSource] }
                        && owner.ResolvesErlangBif(call))
                    {
                        return Check(
                            current,
                            clause,
                            mapSource,
                            new RequiredMap(need),
                            depth
                        );
                    }

                    return call.Module is null && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                        && (target.IsInlineFailure || Follow(
                            target,
                            -1,
                            need,
                            depth
                        ));
                }
                if (need is RequiredTuple tuple)
                {
                    if (value is Expr.Tuple result)
                    {
                        return result.Items.Count == tuple.Width && (tuple.Tag is null
                                || result.Items[0] is Expr.Literal { Value: Atom key } && key.Equals(tuple.Tag))
                            && (tuple.Nested is null ? Witness()
                                : Check(
                                    current,
                                    clause,
                                    result.Items[tuple.Field],
                                    tuple.Nested,
                                    depth
                                ));
                    }

                    return tuple.Nested is null && (value switch
                    {
                        Expr.RecordConstruction record => record.Definition.Fields.Count + 1 == tuple.Width
                            && record.Definition.Name == tuple.Tag?.Name && Witness(),
                        Expr.RecordUpdate update => update.Arity == tuple.Width && update.Name == tuple.Tag?.Name && Witness(),
                        _ => false
                    });
                }
                if (need is RequiredList list)
                {
                    if (IsNilExpression(value))
                    {
                        return Witness();
                    }
                    if (value is Expr.List cons)
                    {
                        return (list.Item is null || cons.Items.All(item => Check(
                            current,
                            clause,
                            item,
                            list.Item,
                            depth
                        )))
                            && (cons.Tail is null ? Witness() : Check(
                                current,
                                clause,
                                cons.Tail,
                                list,
                                depth
                            ));
                    }
                    if (value is Expr.Binary { Operator: ErlangOperators.Append } append)
                    {
                        return (list.Item is null || Check(
                            current,
                            clause,
                            append.Left,
                            list,
                            depth
                        ))
                            && Check(
                                current,
                                clause,
                                append.Right,
                                list,
                                depth
                            );
                    }
                    if (value is Expr.ListComprehension
                        {
                            Items: [var element], Qualifiers: [
                        ComprehensionQualifier.Generator { Pattern: Pattern.Variable key }, ..]
                        } comprehension)
                    {
                        if (list.Item is null)
                        {
                            return Witness();
                        }

                        return element is Expr.Call
                        {
                            Function: AutoImportNames.MapGet, DynamicRemote: false, Arguments: [
                            _, Expr.Variable map]
                        } read && owner.ResolvesErlangBif(read) && map.Name != key.Name
                            && comprehension.Qualifiers.Skip(1).All(q => q is ComprehensionQualifier.Filter filter
                                && !LocalFunctionEntries.Walk(filter.Expression).Any(x => x is Expr.Match or Expr.MaybeMatch))
                            && Check(
                                current,
                                clause,
                                map,
                                new RequiredMap(list.Item),
                                depth
                            );
                    }
                }
                if (need is RequiredMap values && value is Expr.MapComprehension
                    {
                        Fields: [{ Value: Expr.Variable output }], Qualifiers: [
                            ComprehensionQualifier.Generator { Pattern: AliasPattern row, Source: var source }
                        ]
                    } && TryReadPatternAlias(row, out var nameBound, out _) && !IsWildcard(nameBound)
                        && output.Name == nameBound.Name)
                {
                    return Check(
                        current,
                        clause,
                        source,
                        new RequiredList(values.Value),
                        depth
                    );
                }

                return false;
            }

            static ShapeDemand? FromPattern(Pattern pattern, string name, ShapeDemand need)
            {
                if (pattern is Pattern.Variable variable && variable.Name == name
                    || need is RequiredList && pattern is Pattern.List { Tail: Pattern.Variable tail } && tail.Name == name)
                {
                    return need;
                }
                if (pattern is Erlang.Pattern.List { Items: [AliasPattern alias] }
                    && TryReadPatternAlias(alias, out var whole, out _) && whole.Name == name)
                {
                    return new RequiredList(need);
                }
                if (pattern is Pattern.Tuple tuple)
                {
                    for (int i = 0; i < tuple.Items.Count; i++)
                    {
                        if (FromPattern(tuple.Items[i], name, need) is { } nested)
                        {
                            return new RequiredTuple(
                                tuple.Items.Count,
                                null,
                                i,
                                nested
                            );
                        }
                    }
                }

                return null;
            }
        }

        private bool TryEmitProjectedStateFold(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var any], Tail: Pattern.Variable rest }, Pattern.Variable acc],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable next, Expr.Variable retained
                    ]
                    } skip
                } || !IsWildcard(any) || !DistinctBindings(rest, acc) || skip.Function != function.Name
                || rest.Name != next.Name || acc.Name != retained.Name || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, Pattern.Variable last], Body: Expr.Variable result
                } || !IsEmptyListPattern(nil) || IsWildcard(last) || result.Name != last.Name)
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (Clause c in function.Clauses.SkipLast(2))
            {
                if (c is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable { } }, Pattern.Variable { }
                ]
                    } || !HasTupleTag(tuple, out var tag))
                {
                    return false;
                }
                rows.Add(new(c, tuple, tag));
            }

            return EmitRewriteWidths(
                rows,
                2,
                Read,
                () => EmitRegisterTailTarget(skip, 2),
                ProvesStructuralValue(function, 0, new RequiredList()),
                () => owner.MoveToX0(XRegisterTag, 1)
            );

            Action? Read(RewriteLabels labels, RewriteRow[] group)
            {
                var dispatch = ReadRewriteKeys(
                    labels,
                    3,
                    group.GroupBy(row => row.Tag),
                    branches =>
                {
                    if (branches is not [var one] || one.Clause is not
                        {
                            Patterns: [Pattern.List { Tail: Pattern.Variable tail }, Pattern.Variable state],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable input, Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable prior] } step
                            ]
                            } loop
                        } || !ReadOnlyField(one.Tuple, out int slot, out _)
                        || one.Tuple.Items[slot] is not Pattern.Tuple pair || !ReadOnlyField(pair, out int field, out var key)
                        || pair.Items[field] is not Pattern.Variable projected || !DistinctBindings(tail, state, projected)
                        || tail.Name != input.Name || argument.Name != projected.Name || state.Name != prior.Name
                        || loop.Function != function.Name || !TryResolveOrdinaryCallTarget(step, out var target))
                    {
                        return null;
                    }

                    return () =>
                    {
                        owner.EmitTuplePart(2, slot, 2);
                        owner.EmitRecordTest(
                            labels.Failure,
                            XRegisterTag,
                            2,
                            key,
                            pair.Items.Count
                        );
                        EmitFrameAllocation(3, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            YRegisterTag,
                            0
                        );
                        owner.EmitTuplePart(2, field, 0);
                        EmitEntryCall(new EntryCall(
                            step,
                            target,
                            [],
                            []
                        ));
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        owner.MoveToX0(YRegisterTag, 0);
                        EmitPreparedFrameTail(new EntryCall(
                            loop,
                            null,
                            [],
                            []
                        ), CallLocation(step, location), 1);
                    };
                }
                );
                if (dispatch is null)
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(2, 0, 3);
                    dispatch();
                };
            }
        }

        private bool TryEmitPairCaseFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable element, AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } test,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom hit }], Body: Expr.Variable original },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom miss }], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail },
                                Expr.Call { Arguments: [Expr.Variable key, Expr.Variable data] } update
                            ]
                            }
                        }
                        ]
                    }
                }
            ] || !TryReadPatternAlias(alias, out var whole, out var pair)
                || pair is not Pattern.Tuple { Items: [Pattern.Variable stack, Pattern.Variable state] }
                || !DistinctBindings(
                    element,
                    whole,
                    stack,
                    state
                ) || whole.Name != original.Name || hit.Equals(miss)
                || AtomDispatchOrder.Compare(hit, miss) <= 0 || element.Name != first.Name || state.Name != second.Name
                || element.Name != head.Name || stack.Name != tail.Name || key.Name != first.Name || data.Name != second.Name
                || !TryResolveOrdinaryCallTarget(test, out var source) || !TryResolveOrdinaryCallTarget(update, out var target)
                || !ProvesStructuralValue(function, 1, new RequiredTuple(2)))
            {
                return false;
            }

            int keep = Label();
            int push = Label();
            int fail = Label();
            EmitFrameAllocation(2, 4);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeProjection(1, 0, 1);
            EmitRangeProjection(1, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitEntryCall(new EntryCall(
                test,
                source,
                [],
                []
            ));
            EmitAtomMatrixSelection(0, fail, [(miss, push), (hit, keep)]);
            Mark(keep);
            owner.MoveToX0(YRegisterTag, 2);
            owner.EmitFrameReturn(4);
            Mark(push);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveToX0(YRegisterTag, 1);
            var previous = CallLocation(test, location);
            EmitEntryCall(new EntryCall(
                update,
                target,
                [],
                []
            ), previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(fail);
            EmitCaseEnd(previous);

            return true;
        }

        private bool TryEmitMapValueFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable key], Tail: Pattern.Variable tail },
                        Pattern.Variable map, Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple tuple,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.MapGet, Arguments: [
                                Expr.Variable query, Expr.Variable table
                            ]
                            } lookup
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable newer, Pattern.Variable updated] },
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable field, Expr.Tuple { Items: [Expr.Variable prior, Expr.Variable initial] }
                            ]
                            } step
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable work, Expr.Variable same, Expr.Variable result
                        ]
                        } next
                    ]
                    }
                },
                { Guard: null, Patterns: [var empty, Pattern.Variable ignored, Pattern.Variable final], Body: Expr.Variable answer }
            ] || !IsEmptyListPattern(empty) || IsWildcard(final) || ignored.Name == final.Name || final.Name != answer.Name
                || !ReadOnlyField(tuple, out int index, out var tag) || tuple.Items[index] is not Pattern.Variable value
                || !DistinctBindings(
                    key,
                    tail,
                    map,
                    state,
                    value,
                    newer,
                    updated
                ) || query.Name != key.Name || table.Name != map.Name
                || !owner.ResolvesErlangBif(lookup) || field.Name != value.Name || tail.Name != prior.Name || state.Name != initial.Name
                || next.Function != function.Name || newer.Name != work.Name || map.Name != same.Name || updated.Name != result.Name
                || !TryResolveOrdinaryCallTarget(step, out var target) || step.Module is not null || target is not null
                || !localFunctions.TryGetValue((step.Function, 2), out var reducer)
                || !ProvesStructuralValue(reducer, -1, new RequiredTuple(2))
                || !ProvesStructuralValue(function, 1, new RequiredMap(new RequiredTuple(tuple.Items.Count, tag))))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(lookup, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 1, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(3, index, 0);
            EmitEntryCall(new EntryCall(
                step,
                null,
                [],
                []
            ), CallLocation(lookup, location));
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), CallLocation(step, location), 1);
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }


        private bool TryEmitFilterAndMapRows(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^1] is not { Guard: null, Patterns: [var nil] } empty
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty.Body) || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Variable item], Tail: Expr.Call copy }
                } || !DistinctBindings(head, tail) || head.Name != item.Name || !Self(copy, tail))
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Tuple { Items.Count: 2 } tuple], Tail: Pattern.Variable { } }
                ]
                    } || !HasTupleTag(tuple, out var tag))
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }

            var labels = new RewriteLabels(owner.nextLabel);
            var dispatch = ReadRewriteKeys(
                labels,
                2,
                rows.GroupBy(row => row.Tag),
                Plan
            );
            if (dispatch is null)
            {
                return false;
            }
            labels.Failure = labels.Reserve();
            int finish = labels.Reserve();
            int info = owner.nextLabel - 2;
            owner.nextLabel = labels.Next;
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, labels.Failure);
            owner.EmitTuplePart(1, 0, 2);
            dispatch();
            Mark(labels.Failure);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                copy,
                null,
                [],
                []
            ));
            ReturnSavedHead();
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.instructions.WriteByte(Return);

            return true;

            bool Self(Expr.Call call, Pattern.Variable input) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] }
                && call.Function == function.Name && input.Name == arg.Name && !IsWildcard(input);

            Action? Plan(RewriteRow[] arms)
            {
                if (arms is not [var row] || row.Clause.Patterns[0] is not Pattern.List { Tail: Pattern.Variable rest })
                {
                    return null;
                }
                if (IsWildcard(row.Tuple.Items[1]) && row.Clause.Body is Expr.Call skip && Self(skip, rest))
                {
                    return () => EmitRegisterTailTarget(skip, 1);
                }
                if (row.Tuple.Items[1] is not Pattern.Variable data || row.Clause.Body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call { Arguments: [Expr.Variable input] } map },
                    Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Variable output] }],
                            Tail: Expr.Call recurse
                        }
                ]
                    } || !DistinctBindings(rest, data, saved) || input.Name != data.Name || saved.Name != output.Name
                    || !Self(recurse, rest) || !TryResolveOrdinaryCallTarget(map, out var module))
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(2, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                    owner.EmitTuplePart(1, 1, 0);
                    EmitEntryCall(new EntryCall(
                        map,
                        module,
                        [],
                        []
                    ));
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitEntryCall(new EntryCall(
                        recurse,
                        null,
                        [],
                        []
                    ), CallLocation(map, location));
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(key);
                    owner.Operand(YRegisterTag, 0);
                    ReturnCons(() => owner.Operand(XRegisterTag, 1), 1);
                };
            }
        }
    }
}
