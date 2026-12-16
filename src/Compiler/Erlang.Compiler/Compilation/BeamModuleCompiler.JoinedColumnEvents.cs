using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ColumnEffect(EntryCall Plan, int Destination, int[]? Elements);

        private List<ColumnEffect>? ReadColumnEffects(Expr.Sequence group, string[] slots)
        {
            var effects = new List<ColumnEffect>();
            foreach (var expression in group.Items)
            {
                if (expression is not Expr.Call call)
                {
                    return null;
                }

                int destination = -1;
                int[]? fields = null;
                for (int index = 0; index < call.Arguments.Count; index++)
                {
                    if (call.Arguments[index] is Expr.Tuple tuple)
                    {
                        if (destination != -1 || tuple.Items.Count == 0)
                        {
                            return null;
                        }

                        fields = tuple.Items.Select(field => field is Expr.Variable v ? Array.IndexOf(slots, v.Name) : -1).ToArray();
                        if (fields.Any(slot => slot < 0))
                        {
                            return null;
                        }

                        destination = index;
                    }
                }

                EntryCall? plan = ReadEntryCall(
                    call,
                    [],
                    slots,
                    preparedOperand: destination
                );
                if (plan is null && call is { Function: AutoImportNames.Link, Arguments: [Expr.Variable target], DynamicRemote: false }
                    && owner.ResolvesErlangBif(call) && Array.IndexOf(slots, target.Name) >= 0)
                {
                    plan = new EntryCall(
                        call,
                        ErlangModuleNames.Module,
                        [],
                        [],
                        [(0, Array.IndexOf(slots, target.Name))]
                    );
                }

                if (plan is null)
                {
                    return null;
                }

                effects.Add(new(plan, destination, fields));
            }

            return effects;
        }

        private void EmitColumnEffects(List<ColumnEffect> effects, BeamSourceLocation at, int[] expired)
        {
            foreach (var effect in effects)
            {
                if (effect.Elements is { } tuple)
                {
                    EmitOwnedRecordHeap(tuple.Length + 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, tuple.Length, effect.Destination);
                    foreach (int slot in tuple)
                    {
                        owner.Operand(YRegisterTag, slot);
                    }
                }

                var plan = effect.Plan;
                owner.EmitOrderedTailMoves(
                    plan.Moves,
                    plan.Constants,
                    plan.SavedInputs,
                    ReferenceEquals(effect, effects[^1]) ? expired : null
                );
                at = EmitBranchCall(plan.Call with { Module = plan.Module }, at);
            }
        }

        private sealed record DictionaryEvent(Atom Tag, Atom Absent, Expr.Call Effect);

        private DictionaryEvent? ReadDictionaryEvent(Clause row, Atom response)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key, Erlang.Pattern.Variable unused] },
                        Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Case
                        {
                            Value: var probe, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable name], Body: Expr.Call action }
                                ]
                        },
                            Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable end] }
                        ]
                    }
                }
                || !DistinctBindings(key, state, name) || !IsWildcard(unused) && !DistinctBindings(
                    key,
                    state,
                    unused,
                    name
                )
                || !IsDirectStateBif(probe, AutoImportNames.Get, key.Name) || !MatchesVariables(action.Arguments, name, key)
                || !TryResolveOrdinaryCallTarget(action, out var module) || !reply.Value.Equals(response) || state.Name != end.Name)
            {
                return null;
            }

            return new(tag, missing, action with { Module = module });
        }

        private void EmitDictionaryEvent(DictionaryEvent read, Atom response)
        {
            int skip = Label();
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            EmitDictionaryProbe(3, 0);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(read.Absent);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitBranchCall(read.Effect, location);
            Mark(skip);
            EmitStackPair(response, 0, 1);
        }

        private bool TryEmitJoinedColumnEvents(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key, Erlang.Pattern.Variable result] },
                        Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, var record] },
                            Value: Expr.Call { Arguments.Count: 3 } read
                        } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable filtered, Value: Expr.Call { Arguments.Count: 3 } filter },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable applied }] } update
                        },
                            Expr.If { Clauses: [var retry, var done] }
                        ]
                    }
                },
                var dictionary,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable keep],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable value] }
                }
            ]
                || IsWildcard(keep) || keep.Name != value.Name || ignored.Name == keep.Name
                || ReadDictionaryEvent(dictionary, reply) is not { } alternative || alternative.Tag.Equals(tag)
                || !DistinctBindings(
                    key,
                    result,
                    state,
                    filtered,
                    next
                ) || applied.Name != filtered.Name
                || ReadRecordColumnCall(read, key.Name, state.Name) is not { } find
                || ReadRecordColumnCall(
                    filter,
                    key.Name,
                    state.Name,
                    find.Column
                ) is not { } change
                || !WritesColumn(update, find.Column) || ReadEventRecord(record) is not { Alias: null } row
                || !row.Fields.ContainsKey(key.Name) || row.Fields.Keys.Any(name =>
                    name == result.Name || name == state.Name || name == filtered.Name || name == next.Name))
            {
                return false;
            }

            if (retry is not
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Variable flag,
                        Right: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable compared, Right: var expected }
                    },
                    Body: Expr.Call
                    {
                        Arguments: [
                            Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable data, Expr.Variable context] }], Tail: Expr.Variable rest },
                            Expr.Variable changed
                        ]
                    } again
                }
                || done is not
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            { Guard: Expr.Variable sameFlag, Patterns: [var any], Body: Expr.Literal },
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, var payload] }],
                                Body: Expr.Literal
                            },
                            { Guard: null, Patterns: [var otherwise], Body: Expr.Sequence { Items.Count: > 0 } work }
                                ]
                        },
                            Expr.Call { Arguments: [Expr.Variable client, Expr.Variable response] } effect,
                            Expr.Call { Arguments: [Expr.Variable remaining, Expr.Variable continued] } tail
                        ]
                    }
                }
                || !IsEffectWildcard(any) || !IsEffectWildcard(payload) || !IsEffectWildcard(otherwise)
                || compared.Name != result.Name || selected.Name != result.Name || response.Name != result.Name
                || changed.Name != next.Name || continued.Name != next.Name || context.Name != client.Name
                || rest.Name != remaining.Name || flag.Name != sameFlag.Name
                || !AttributeLiteral.TryNormalizeConstant(expected, out var sentinel)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || !TryResolveOrdinaryCallTarget(again, out var retryModule) || !TryResolveOrdinaryCallTarget(tail, out var tailModule))
            {
                return false;
            }

            string[] projected = [key.Name, data.Name, context.Name, flag.Name, rest.Name];
            if (projected.Distinct(StringComparer.Ordinal).Count() != projected.Length || !projected.All(row.Fields.ContainsKey)
                || row.Fields.Keys.Except(projected).ToArray() is not [var extra]
                || ReadColumnEffects(work, [rest.Name, context.Name, extra, key.Name, result.Name, next.Name]) is not { } effects)
            {
                return false;
            }

            int first = Label();
            int fallback = Label();
            int unknown = Label();
            int invalid = Label();
            int mismatch = Label();
            int nonFlag = Label();
            int run = Label();
            int acknowledge = Label();
            owner.EmitTupleCheck(0, 3, unknown);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            EmitAtomMatrixSelection(2, unknown, new[] { (tag, first), (alternative.Tag, fallback) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(first);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                Term.A(find.Column.Name),
                find.Column.Arity
            );
            EmitFrameAllocation(4, 6);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(0, 4);
            SaveOutgoingX(1, 5);
            var at = EmitColumnCall(
                find,
                XRegisterTag,
                1,
                XRegisterTag,
                3,
                location
            );
            owner.EmitRecordTest(
                mismatch,
                XRegisterTag,
                0,
                ok,
                2
            );
            EmitColumnMatch(
                row,
                key.Name,
                2,
                3,
                mismatch
            );
            at = EmitColumnCall(
                change,
                YRegisterTag,
                5,
                YRegisterTag,
                3,
                at
            );
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                5,
                5,
                [(find.Column.Index, XRegisterTag, 0, null)],
                targetTag: YRegisterTag
            );

            // The alias stays live until the guard has chosen which remaining field to read.
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, row.Fields[context.Name]);
            owner.Operand(YRegisterTag, 1);
            EmitSavedRecordField(2, row.Fields[flag.Name], 0);
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, row.Fields[rest.Name]);
            owner.Operand(YRegisterTag, 0);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, nonFlag);
            owner.Op(ExactEqualTest, LabelTag, acknowledge);
            owner.Operand(YRegisterTag, 4);
            owner.LiteralOperand(sentinel);
            EmitOwnedRecordHeap(5, 0);
            EmitSavedRecordField(2, row.Fields[data.Name], 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(5, 1);
            EmitPreparedFrameTail(new EntryCall(
                again,
                retryModule,
                [],
                []
            ), at, 6);
            Mark(nonFlag);
            owner.EmitRecordTest(
                run,
                YRegisterTag,
                4,
                skip,
                2
            );
            owner.Op(Jump, LabelTag, acknowledge);
            Mark(run);
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, row.Fields[extra]);
            owner.Operand(YRegisterTag, 2);
            EmitColumnEffects(effects, at, [2, 3]);

            Mark(acknowledge);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 2);
            at = EmitBranchCall(effect with { Module = effectModule }, at);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                tailModule,
                [],
                []
            ), at, 2);

            Mark(fallback);
            EmitDictionaryEvent(alternative, reply);
            Mark(unknown);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(reply, 1);
            owner.instructions.WriteByte(Return);
            Mark(mismatch);
            if (match.SourceLine != 0)
            {
                owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(invalid);
            owner.EmitLine(CallLocation(read, location));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }
    }
}
