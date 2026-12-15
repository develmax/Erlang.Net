using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool IsMapTake(Expr.Call call) =>
            call is { Module: MapModuleNames.Module, Function: MapModuleNames.Take, DynamicRemote: false, Arguments.Count: 2 };

        private void EmitTakeTest(int missing)
        {
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
        }

        private bool TryEmitFilteredTake(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable map, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call take, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal marker,
                            Erlang.Pattern.Variable rest]
                            }], Body: Expr.Call skip
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable found,
                            Erlang.Pattern.Variable next]
                            }], Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable remaining, Expr.Variable reduced, Expr.List
                                {
                                    Items: [Expr.Tuple { Items: var elements }], Tail: Expr.Variable saved
                                }]
                            } keep
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable result, Erlang.Pattern.Variable output],
                    Body: Expr.Tuple { Items: var pair }
                }]
                || !IsMapTake(take) || !MatchesVariables(take.Arguments, key, map)
                || !DistinctBindings(
                    key,
                    tail,
                    map,
                    acc,
                    rest
                ) || !DistinctBindings(
                    key,
                    tail,
                    map,
                    acc,
                    found,
                    next
                )
                || !HasOrdinaryClosedTryTarget(skip) || !HasOrdinaryClosedTryTarget(keep)
                || !MatchesVariables(
                    skip.Arguments,
                    tail,
                    rest,
                    acc
                )
                || remaining.Name != tail.Name || reduced.Name != next.Name || saved.Name != acc.Name
                || !MatchesVariables(elements, key, found) || !IsEmptyListPattern(nil)
                || !DistinctBindings(result, output) || !MatchesVariables(pair, result, output))
            {
                return false;
            }

            // maps:take/2 raises on a bad map. The sole non-tuple value
            // reaching the case failure is the missing-key atom.
            int collect = Label();
            int empty = Label();
            int missing = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            EmitBranchCall(take, location);
            EmitTakeTest(missing);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitExactInput(1, marker.Value, collect);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                skip,
                null,
                true,
                3
            );

            Mark(collect);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                keep,
                null,
                true,
                3
            );

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            Mark(missing);
            owner.instructions.WriteByte(CaseEnd);
            owner.LiteralOperand(Term.A(MapResultAtoms.Error));

            return true;
        }

        private bool TryEmitSharedTakeFailure(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.Variable context,
                    Erlang.Pattern.Variable value, Erlang.Pattern.Variable map],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable key]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call take, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable payload,
                                Erlang.Pattern.Variable rest]
                                    }], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable transformed, Value: Expr.Call convert },
                                    Expr.Tuple { Items: [Expr.Call build, Expr.Variable retained] }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                                    Body: Expr.Tuple { Items: var inner }
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }],
                            Body: Expr.Tuple { Items: var outer }
                        }]
                    }
                } row]
                || !IndependentVariables(row.Patterns) || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), key, payload, rest, transformed])
                || !MatchesVariables(inner, value, map) || !MatchesVariables(outer, value, map)
                || !IsMapTake(take) || !MatchesVariables(take.Arguments, key, map) || retained.Name != rest.Name
                || !MatchesVariables(convert.Arguments, context, payload)
                || !MatchesVariables(
                    build.Arguments,
                    context,
                    transformed,
                    value
                )
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(build, out _)
                || ReadEntryCall(query, row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray()) is not { } selector
                || !HasClosedLocalAtomTupleResult(query, other) || !HasExactAtomOrTaggedTupleResult(selector, tag, 2))
            {
                return false;
            }

            // Neither failure path consumes the saved map. Only a proven
            // pair may replace its slot with the remainder.
            int missing = Label();
            EmitFrameAllocation(function.Arity, 3);
            for (int slot = 0; slot < 3; slot++)
            {
                SaveOutgoingX(function.Arity - 1 - slot, slot);
            }
            EmitEntryCall(selector);
            EmitTakeTest(missing);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(take, CallLocation(query, location));
            EmitTakeTest(missing);
            owner.EmitTuplePart(0, 0, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(convert, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(build, at);
            ReturnPair(
                XRegisterTag,
                0,
                1,
                1
            );

            Mark(missing);
            ReturnPair(
                YRegisterTag,
                1,
                0,
                3
            );

            return true;

            void ReturnPair(
                int sourceTag,
                int source,
                int live,
                int frame
            )
            {
                EmitOwnedRecordHeap(3, live);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(sourceTag, source);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private sealed record TaggedTakeRow(
            Atom Tag,
            Expr.Call Take,
            Expr.Call OnMiss,
            Expr.Call? Size,
            Integer? Cardinality,
            AdjacentPairJoin? Join
        );

        private sealed record AdjacentPairJoin(Atom NextTag, Expr.Call Apply);

        private bool TryEmitTaggedTakeRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || !owner.CoreMapCallsEnabled || function.Arity is not (2 or 3))
            {
                return false;
            }

            if (function.Clauses is [var source] && function.Arity == 3
                && ReadTaggedTakeRow(function, source, 3) is { } prefixed)
            {
                EmitProjectList(
                    1,
                    3,
                    4,
                    failure
                );
                EmitDetailRecordTest(
                    3,
                    3,
                    prefixed.Tag,
                    failure
                );
                EmitTaggedTakeBody(prefixed, 3);

                return true;
            }

            if (function.Clauses is not [var first, var second] || function.Arity != 2
                || ReadTaggedTakeRow(function, first, 2) is not { } narrow
                || ReadTaggedTakeRow(function, second, 3) is not { } wide)
            {
                return false;
            }

            int larger = Label();
            int smaller = Label();
            EmitConsAritySwitch(
                1,
                2,
                2,
                smaller,
                3,
                larger,
                failure
            );
            Branch(larger, wide);
            Branch(smaller, narrow);

            return true;

            void Branch(int label, TaggedTakeRow row)
            {
                Mark(label);
                owner.EmitTuplePart(2, 0, 4);
                owner.EmitAtomTest(4, row.Tag.Name, failure);
                EmitTaggedTakeBody(row, 2);
            }
        }

        private TaggedTakeRow? ReadTaggedTakeRow(FunctionDefinition function, Clause clause, int width)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.List
                    {
                        Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail
                    }, ..],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: MapModuleNames.Module, Function: MapModuleNames.Take, DynamicRemote: false
                        } take,
                        Clauses: [..,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable result] }],
                            Body: Expr.List { Tail: Expr.Variable retained } success
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                            Body: var miss
                        }]
                    } decision
                }
                || !TryReadPatternAlias(alias, out var entry, out var record)
                || record is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field, ..]
                } shape
                || shape.Items.Count != width || decision.Clauses.Count != width
                || !MatchesVariables(take.Arguments, key, field) || !IsEffectWildcard(ignored)
                || tail.Name != retained.Name || success.Items.Count == 0
                || success.Items[^1] is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom output }, Expr.Variable stored, ..]
                } tuple
                || tuple.Items.Count != width || !output.Equals(tag) || stored.Name != result.Name)
            {
                return null;
            }

            var scope = new List<Erlang.Pattern.Variable> { key, tail, entry, field };
            Erlang.Pattern.Variable? prefix = null;
            if (function.Arity == 3)
            {
                if (clause.Patterns[2] is not Erlang.Pattern.Variable previous)
                {
                    return null;
                }

                scope.Add(previous);
                prefix = previous;
            }

            if (!MatchesVariables(success.Items.SkipLast(1).ToArray(), prefix is null ? [] : [prefix]))
            {
                return null;
            }

            if (width == 2)
            {
                if (prefix is not null || !DistinctBindings([.. scope, result])
                    || miss is not Expr.Call forward || !MatchesVariables(
                        forward.Arguments,
                        key,
                        tail,
                        entry
                    )
                    || !BindActionCall(ref forward))
                {
                    return null;
                }

                return new(
                    tag,
                    take,
                    forward,
                    null,
                    null,
                    null
                );
            }

            if (shape.Items[2] is not Erlang.Pattern.Variable extra
                || tuple.Items[2] is not Expr.Variable reused || extra.Name != reused.Name
                || !DistinctBindings([.. scope, extra, result])
                || decision.Clauses[0] is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Variable updated] }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Call { Function: AutoImportNames.MapSize, DynamicRemote: false } size,
                        Right: Expr.Literal { Value: Integer count }
                    },
                    Body: var outcome
                }
                || !IsEffectWildcard(skip) || !DistinctBindings([.. scope, extra, updated])
                || !owner.ResolvesErlangBif(size) || !MatchesVariables(size.Arguments, updated)
                || miss is not Expr.List { Tail: Expr.Call next } retry
                || !MatchesVariables(retry.Items, prefix is null ? [entry] : [prefix, entry])
                || !MatchesVariables(next.Arguments, key, tail) || !BindActionCall(ref next))
            {
                return null;
            }

            if (prefix is null)
            {
                return outcome is Expr.Variable rest && rest.Name == tail.Name ? new(
                    tag,
                    take,
                    next,
                    size,
                    count,
                    null
                ) : null;
            }

            return ReadAdjacentPairJoin(
                function,
                outcome,
                prefix,
                tail,
                [.. scope, extra, updated]
            ) is { } join
                ? new(
                    tag,
                    take,
                    next,
                    size,
                    count,
                    join
                ) : null;
        }

        private AdjacentPairJoin? ReadAdjacentPairJoin(
            FunctionDefinition function,
            Expr expression,
            Erlang.Pattern.Variable prefix,
            Erlang.Pattern.Variable tail,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Tuple input,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Variable left] },
                                    Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom second }, Erlang.Pattern.Variable right] }],
                                Tail: Erlang.Pattern.Variable rest
                            }]
                        }],
                        Body: Expr.List { Items: [Expr.Call join], Tail: Expr.Variable result }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable before, Erlang.Pattern.Variable after] }],
                        Body: Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable remaining }
                    }]
                }
                || !MatchesVariables(input.Items, prefix, tail)
                || !DistinctBindings([.. scope, left, right, rest]) || result.Name != rest.Name
                || !DistinctBindings([.. scope, before, after]) || item.Name != before.Name || remaining.Name != after.Name
                || !MatchesVariables(join.Arguments, right, left) || !BindActionCall(ref join))
            {
                return null;
            }

            // Elide the first pattern only when every incoming edge
            // forwards the alias of an already matched tagged pair. A
            // captured function reference or an exported entry is open.
            return HasOnlyLocalCalls(function, 3, ProvesPair) ? new(second, join) : null;

            bool ProvesPair(FunctionDefinition caller, Expr.Call site)
            {
                if (site.Arguments[2] is not Expr.Variable actual)
                {
                    return false;
                }

                foreach (Clause row in caller.Clauses)
                {
                    if (row.Body is Expr.Case branch && branch.Clauses.Any(arm => ReferenceEquals(arm.Body, site))
                        && row.Patterns.Any(pattern => pattern is Erlang.Pattern.List { Items: [AliasPattern matched] }
                            && TryReadPatternAlias(matched, out var name, out var record)
                            && name.Name == actual.Name && name.Name != VariableScopeNames.Wildcard
                            && record is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, _] }
                            && first.Equals(kind)))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private void EmitTaggedTakeBody(TaggedTakeRow row, int arity)
        {
            bool prefix = row.Join is not null;
            int frame = arity + 1;
            EmitFrameAllocation(arity + 2, frame);
            SaveOutgoingX(arity, 0);
            SaveOutgoingX(arity + 1, 1);
            if (prefix)
            {
                SaveOutgoingX(2, 2);
            }

            SaveOutgoingX(0, frame - 1);
            owner.EmitTuplePart(arity, 1, 1);
            var at = EmitBranchCall(row.Take, location);

            // maps:take/2 either raises, returns error, or returns
            // {Value,Map}. Its second element needs no badmap edge.
            int missing = Label();
            EmitTakeTest(missing);
            if (row.Cardinality is null)
            {
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitWrappingPair(row.Tag, 0);
                EmitTakeCons(XRegisterTag, 0, 1);
                owner.EmitFrameReturn(frame);
                Mark(missing);
                for (int slot = 0; slot < frame; slot++)
                {
                    ReloadOutgoingY(slot, frame - slot - 1);
                }

                EmitPreparedFrameTail(new EntryCall(
                    row.OnMiss,
                    row.OnMiss.Module,
                    [],
                    []
                ), at, frame);

                return;
            }

            int rebuild = Label();
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitCallLine(row.Size!, at);
            EmitMapCardinality(
                XRegisterTag,
                0,
                1,
                1,
                0,
                true
            );
            TestMapCardinality(1, row.Cardinality, rebuild);
            at = CallLocation(row.Size!, at);
            if (row.Join is { } join)
            {
                int fallback = Label();
                owner.Op(IsNonemptyList, LabelTag, fallback);
                owner.Operand(YRegisterTag, 1);
                owner.Op(GetList, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, frame - 1);
                EmitDetailRecordTest(
                    0,
                    2,
                    join.NextTag,
                    fallback
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTuplePart(
                    2,
                    1,
                    1,
                    YRegisterTag
                );
                EmitRangeTrim(frame - 1, 1);
                EmitBranchCall(join.Apply, at);
                EmitOwnedRecordHeap(2, 1);
                EmitTakeCons(XRegisterTag, 0, 0);
                owner.EmitFrameReturn(1);
                Mark(fallback);
                EmitOwnedRecordHeap(2, 0);
                EmitTakeCons(YRegisterTag, 2, 1);
            }
            else
            {
                ReloadOutgoingY(1, 0);
            }

            owner.EmitFrameReturn(frame);
            Mark(rebuild);
            EmitOwnedRecordHeap(4 + 2 * (frame - 2), 1);
            owner.EmitTuplePart(
                0,
                2,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(row.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitTakeCons(XRegisterTag, 0, 1);
            if (prefix)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 0);
            }

            owner.EmitFrameReturn(frame);
            Mark(missing);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(frame - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            EmitRangeTrim(2, frame - 2);
            EmitBranchCall(row.OnMiss, at);
            EmitOwnedRecordHeap(2 * (frame - 2), 1);
            for (int slot = frame - 3; slot >= 0; slot--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
            }

            owner.EmitFrameReturn(frame - 2);
        }

        private void EmitTakeCons(int headTag, int register, int tailSlot)
        {
            owner.Op(PutList, headTag, register);
            owner.Operand(YRegisterTag, tailSlot);
            owner.Operand(XRegisterTag, 0);
        }
    }
}
