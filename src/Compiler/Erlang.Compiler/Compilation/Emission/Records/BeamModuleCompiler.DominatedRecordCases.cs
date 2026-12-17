using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DominatedRecordCase(
            EventRecord Record,
            Erlang.Pattern.Variable[] Inputs,
            Expr.Case Choice,
            HashSet<string> Bound
        );

        private DominatedRecordCase? ReadDominatedRecordCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: var shape, Value: Expr.Variable matched }, Expr.Case choice]
                    }
                } row
                ]
                || matched.Name != input.Name || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || ReadEventRecord(shape) is not { Alias: null } record)
            {
                return null;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var bound = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(bound, parameters)
                || !HasProvenRecordInput(
                    function,
                    0,
                    record.Tag.Name,
                    record.Count
                )
                    && !HasOnlyLocalCalls(function, function.Arity, ProvesInput))
            {
                return null;
            }

            return new(
                record,
                parameters,
                choice,
                bound
            );

            bool ProvesInput(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments[0] is Expr.RecordUpdate update)
                {
                    return update.Arity == record.Count && update.Name == record.Tag.Name;
                }

                if (call.Arguments[0] is not Expr.Variable variable)
                {
                    return false;
                }

                {
                    var clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, call));
                    if (clause is null)
                    {
                        return false;
                    }

                    if (clause.Patterns.Any(p => ReadEventRecord(p) is { Alias: { } alias } aliasShape
                        && alias.Name == variable.Name && Same(aliasShape)))
                    {
                        return true;
                    }

                    foreach (var expression in LocalFunctionEntries.Walk(clause.Body))
                    {
                        if (expression is Expr.Sequence sequence)
                        {
                            foreach (var step in sequence.Items)
                            {
                                if (Contains(step))
                                {
                                    break;
                                }

                                if (step is Expr.Match { Value: Expr.Variable basis } match
                                    && basis.Name == variable.Name && Same(ReadEventRecord(match.Pattern)))
                                {
                                    return true;
                                }
                            }
                        }
                        else if (expression is Expr.Case { Value: Expr.Call factory } selected
                            && HasOrdinaryClosedTryTarget(factory)
                            && selected.Clauses.Any(arm => arm.Patterns is [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                            }] && field.Name == variable.Name && Contains(arm.Body)
                            && localFunctions[(factory.Function, factory.Arguments.Count)].Clauses.All(c => Supplies(c.Body, tag))))
                        {
                            return true;
                        }
                    }

                }

                return false;

                bool Contains(Expr expression) => LocalFunctionEntries.Walk(expression).Any(node => ReferenceEquals(node, call));

                bool Same(EventRecord? actual) => actual is not null && actual.Count == record.Count && actual.Tag.Equals(record.Tag);
            }

            bool Supplies(Expr expression, Atom tag)
            {
                if (expression is Expr.Case selected)
                {
                    return selected.Clauses.All(c => Supplies(c.Body, tag));
                }

                var result = expression is Expr.Sequence sequence ? sequence.Items[^1] : expression;
                if (result is Expr.Case branch)
                {
                    return Supplies(branch, tag);
                }

                if (result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, var payload] })
                {
                    return false;
                }

                if (!tag.Equals(key))
                {
                    return true;
                }

                if (payload is Expr.Variable value && expression is Expr.Sequence block)
                {
                    return block.Items.SkipLast(1).Any(item => item is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name, Value: Expr.RecordConstruction created
                    } && name.Name == value.Name && Creates(created));
                }

                return payload is Expr.RecordConstruction direct && Creates(direct);

                bool Creates(Expr.RecordConstruction created) =>
                    created.Definition.Name == record.Tag.Name && created.Definition.Fields.Count + 1 == record.Count;
            }
        }

        private bool TryEmitComparedRecordSwitch(FunctionDefinition function)
        {
            if (function.Arity != 4 || ReadDominatedRecordCase(function) is not { } plan
                || ReadPairInspection(plan.Choice, plan.Bound) is not { Read.Arguments: [Expr.Call prefix] } comparison
                || prefix.Arguments is not [Expr.Variable key, Expr.Variable requested]
                || requested.Name != plan.Inputs[2].Name || !TryResolveOrdinaryCallTarget(prefix, out var pm)
                || !plan.Record.Fields.TryGetValue(key.Name, out int shared)
                || ReadOtherPair(comparison, plan.Bound) is not { } miss
                || miss.Body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom failure }, Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom diagnostic }, Expr.Call lookup, Expr.Variable detail]
                    }]
                }
                || detail.Name != miss.Field.Name || lookup.Arguments is not [Expr.Variable again, Expr.Variable desired]
                || again.Name != key.Name || desired.Name != requested.Name || !TryResolveOrdinaryCallTarget(lookup, out var lm)
                || SkipIgnoredLiterals(comparison.Body) is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Arguments: [Expr.Variable previous] } first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call second },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable delta,
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus,
                            Left: Expr.Variable left, Right: Expr.Variable right
                        } difference
                    },
                        Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Less, Left: Expr.Variable tested,
                                Right: Expr.Literal { Value: Integer limit }
                            },
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom outer }, Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom inner }, Expr.Call rejected]
                                }]
                            }
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var replacement }
                            ]
                    }
                    ]
                }
                || !BindOnce(
                    plan.Bound,
                    a,
                    b,
                    delta
                ) || !plan.Record.Fields.TryGetValue(previous.Name, out int old)
                || !MatchesVariables(second.Arguments, comparison.Value) || left.Name != b.Name || right.Name != a.Name
                || tested.Name != delta.Name || !TryResolveOrdinaryCallTarget(first, out var fm)
                || !TryResolveOrdinaryCallTarget(second, out var sm)
                || rejected.Arguments is not [Expr.Variable original, Expr.Variable position] || original.Name != key.Name
                || !plan.Record.Fields.TryGetValue(position.Name, out int index)
                || !TryResolveOrdinaryCallTarget(rejected, out var rm)
                || ReadPairInspection(replacement, plan.Bound) is not { } change
                || change.Read.Arguments is not [Expr.Variable input, Expr.Variable selection, Expr.Variable extra]
                || input.Name != key.Name || selection.Name != requested.Name
                || !plan.Record.Fields.TryGetValue(extra.Name, out int state) || !HasFixedTupleCallResult(change.Read, 2)
                || change.Otherwise is not { Patterns: [Erlang.Pattern.Variable rest], Body: Expr.Variable pass }
                || !BindOnce(plan.Bound, rest) || pass.Name != rest.Name
                || change.Body is not Expr.Sequence { Items: [var effect, Expr.Call tail] }
                || !MatchesVariables(
                    tail.Arguments,
                    change.Value,
                    plan.Inputs[1],
                    plan.Inputs[3]
                )
                || !TryResolveOrdinaryCallTarget(tail, out var tm))
            {
                return false;
            }

            if (effect is Expr.Match discard && IsEffectWildcard(discard.Pattern))
            {
                effect = discard.Value;
            }
            if (effect is not Expr.Call cleanup || !MatchesVariables(cleanup.Arguments, plan.Inputs[0])
                || !TryResolveOrdinaryCallTarget(cleanup, out var cm))
            {
                return false;
            }

            int allowed = Label();
            int keep = Label();
            int error = Label();
            EmitFrameAllocation(4, 6);
            EmitFrameInitialization(0, 1);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 5 - i);
            }
            EmitRangeProjection(0, shared, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(prefix with { Module = pm }, location);
            var compared = EmitBranchCall(comparison.Read, at);
            EmitPairInspectionBranch(comparison.Tag, 0, error);

            EmitSavedRecordField(5, old, 0);
            at = EmitBranchCall(first with { Module = fm }, compared);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(second with { Module = sm }, at);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            EmitPayloadArithmetic(
                difference,
                0,
                1,
                () => owner.Operand(XRegisterTag, 0),
                () => owner.Operand(YRegisterTag, 0),
                0
            );
            owner.Op(IsLess, LabelTag, allowed);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(limit);
            EmitSavedRecordField(5, index, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(6, 0);
            EmitBranchCall(rejected with { Module = rm }, at);
            EmitNestedTagResult((outer, inner), 0, 0);

            Mark(allowed);
            EmitSavedRecordField(5, state, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([0, 1, 3]);
            at = EmitBranchCall(change.Read, at);
            SaveOutgoingX(0, 3);
            EmitProvenTupleTag(
                0,
                change.Tag,
                2,
                keep
            );
            ReloadOutgoingY(5, 0);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                5
            );
            EmitRangeTrim(3, 3);
            at = EmitBranchCall(cleanup with { Module = cm }, at);
            EmitSavedRecordField(0, 1, 0);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(1, 1);
            EmitPreparedFrameTail(new(
                tail,
                tm,
                [],
                []
            ), at, 3);
            Mark(keep);
            owner.EmitFrameReturn(6);

            Mark(error);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            EmitRangeTrim(5, 1);
            EmitBranchCall(lookup with { Module = lm }, compared);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(diagnostic);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitWrappingPair(failure, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
