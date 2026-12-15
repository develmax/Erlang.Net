using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateGate(
            Atom Tag,
            int Width,
            int Field,
            Atom Excluded
        );

        private static StateGate? ReadStateGate(Expr? guard, Erlang.Pattern.Variable state) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.ExactNotEqual,
                Left: Expr.RecordAccess { Value: Expr.Variable source } field,
                Right: Expr.Literal { Value: Atom excluded }
            } && source.Name == state.Name
                ? new StateGate(
                    Term.A(field.Name),
                    field.Arity,
                    field.Index,
                    excluded
                )
                : null;

        private void EmitStateGate(
            StateGate gate,
            int sourceTag,
            int source,
            int temporary,
            int malformed,
            int disabled
        )
        {
            owner.EmitRecordTest(
                malformed,
                sourceTag,
                source,
                gate.Tag,
                gate.Width
            );
            owner.EmitTuplePart(
                source,
                gate.Field,
                temporary,
                sourceTag
            );
            owner.Op(ExactNotEqualTest, LabelTag, disabled);
            owner.Operand(XRegisterTag, temporary);
            owner.LiteralOperand(gate.Excluded);
        }

        private sealed record StateLookup(
            Expr.Case Stop,
            Term Terminal,
            Expr.Case Open,
            Expr.Call First,
            Expr.Call Second,
            Expr.Call Lookup,
            Expr.Call Metadata,
            Expr.Call Build
        );

        private StateLookup? ReadStateLookup(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state]
                || clause.Body is not Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable node] } stop } outer
                || !ReadBooleanBranches(outer, out var done, out var next) || !TryFoldSourceConstant(done, out var terminal)
                || next is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable value] } open, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Tuple { Items: var fallback } },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Arguments: [Expr.Variable left] } first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call { Arguments: [Expr.Variable right] } second },
                        Expr.Case
                            {
                                Value: Expr.Call { Arguments: var args } lookup, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable result] }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Call
                                        {
                                            Arguments: [
                                Expr.Call { Arguments: [Expr.Variable original] } info, Expr.Variable name]
                                        } make, Expr.Variable returned]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Tuple { Items: var miss } }
                        ]
                            }
                    ]
                        }
                    }
                ]
                } inner
                || !DistinctBindings(
                    input,
                    state,
                    a,
                    b,
                    key,
                    result
                )
                || !MatchesVariables(fallback, input, state) || !MatchesVariables(miss, input, state)
                || !MatchesVariables(
                    args,
                    a,
                    b,
                    state
                )
                || node.Name != input.Name || value.Name != input.Name || left.Name != input.Name
                || right.Name != input.Name || original.Name != input.Name || name.Name != key.Name || returned.Name != result.Name
                || !HasOrdinaryClosedTryTarget(lookup) || !HasOnlyProjectionOutcomes(lookup, [absent], null)
                || !new[] { stop, open, first, second, info, make }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return new(
                outer,
                terminal,
                inner,
                first,
                second,
                lookup,
                info,
                make
            );
        }

        private void EmitStateLookup(
            StateLookup plan,
            int terminal,
            int inspect,
            int lookup,
            int unchanged,
            int disabled
        )
        {
            int invalidInner = Label();
            int invalidOuter = Label();

            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            EmitBranchCall((Expr.Call)plan.Stop.Value, location);
            EmitBooleanSelector(terminal, inspect, invalidOuter);
            owner.EmitConstant(plan.Terminal, 0);
            owner.EmitFrameReturn(3);
            Mark(inspect);
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall((Expr.Call)plan.Open.Value, location);
            EmitBooleanSelector(lookup, unchanged, invalidInner);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(plan.First, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(plan.Second, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(plan.Lookup, at);
            SaveOutgoingX(0, 0);
            EmitAtomOrPairCheck(unchanged);
            owner.EmitTuplePart(
                0,
                1,
                1,
                XRegisterTag,
                YRegisterTag
            );
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(plan.Metadata, at);
            owner.EmitTuplePart(
                1,
                0,
                1,
                YRegisterTag
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Build, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            EmitUnchangedState(3);
            Mark(disabled);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalidInner);
            EmitCaseEnd(CaseSourceLocation(plan.Open));
            Mark(invalidOuter);
            EmitCaseEnd(CaseSourceLocation(plan.Stop));
        }

        private void EmitUnchangedState(int size)
        {
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, size - 1);
            owner.Operand(YRegisterTag, size - 2);
            owner.EmitFrameReturn(size);
        }

        private sealed record StateExtension(Expr.Call Project, Expr.Call Extend);

        private sealed record StatePush(
            Expr.Call Fold,
            Expr.FunctionReference Reference,
            int Entry,
            StateExtension Empty,
            StateExtension Present,
            Expr.Call Add,
            int Value,
            int Saved,
            Expr.Call Merge,
            Atom Tag
        );

        private StatePush? ReadStatePush(
            Expr body,
            EventRecord node,
            Erlang.Pattern.Variable state,
            StateGate gate
        )
        {
            if (node.Alias is not { } root || node.Fields.Count != 1
                || body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft, DynamicRemote: false,
                        Arguments: [Expr.FunctionReference { Arity: 2 } callback, var seed, Expr.Variable input]
                    } fold,
                    Clauses: [
                    {
                        Patterns: [var empty], Guard: var guard, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable plain, Value: Expr.Call { Arguments: [Expr.Variable item] } read },
                            Expr.Tuple { Items: [Expr.Variable outer, Expr.Call { Arguments: var plainArgs } apply] }
                        ]
                        }
                    },
                    { Patterns: [var nil], Guard: null, Body: Expr.Tuple { Items: var unchanged } },
                    {
                        Patterns: [Erlang.Pattern.Variable keys], Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call { Arguments: [Expr.Variable original] } project },
                            Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call { Arguments: var projected } extend },
                            Expr.Match { Pattern: Erlang.Pattern.Variable edited, Value: Expr.Call { Arguments: var appended } add },
                            Expr.Match { Pattern: var fields, Value: Expr.Variable result },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable final, Value: Expr.RecordUpdate
                                {
                                    Value: Expr.Variable source,
                                    Fields: [
                                    { Value: Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right] } merge } first,
                                    { Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable inputCopy, Expr.Variable keyCopy, Expr.Variable saved, Expr.Variable prior] } } second
                                ]
                                } update
                            },
                            Expr.Tuple { Items: [Expr.RecordUpdate { Value: Expr.Variable target, Fields: [{ Value: var clear } replacement] } edit, Expr.Variable output] }
                        ]
                        }
                    }
                    ]
                }
                || !entries.TryGetValue((callback.Name, 2), out int entry)
                || !IsNilExpression(seed) || !IsEmptyListPattern(empty) || !IsEmptyListPattern(nil)
                || ReadStateGate(guard, state) != gate || !MatchesVariables(unchanged, root, state)
                || !node.Fields.TryGetValue(input.Name, out int field) || input.Name != item.Name || input.Name != original.Name
                || input.Name != inputCopy.Name || outer.Name != root.Name || plain.Name == input.Name
                || !DistinctBindings(root, state, plain) || !MatchesVariables(plainArgs, plain, state)
                || !MatchesVariables(projected, value, state) || !MatchesVariables(appended, keys, next)
                || result.Name != edited.Name || source.Name != edited.Name || update.Name != gate.Tag.Name || update.Arity != gate.Width
                || ReadEventRecord(fields) is not { Alias: null, Fields.Count: 2 } current
                || !current.Tag.Equals(gate.Tag) || current.Count != gate.Width
                || !current.Fields.TryGetValue(right.Name, out int selected) || !current.Fields.TryGetValue(prior.Name, out int previous)
                || selected >= previous || first.Index != selected || second.Index != previous
                || left.Name != value.Name || keyCopy.Name != keys.Name || saved.Name != right.Name
                || output.Name != final.Name || target.Name != root.Name || edit.Name != node.Tag.Name || edit.Arity != node.Count
                || replacement.Index != field || !IsNilExpression(clear)
                || !new[] { input.Name, keys.Name, value.Name, next.Name, edited.Name, final.Name, right.Name, prior.Name, root.Name, state.Name }
                    .All(new HashSet<string> { VariableScopeNames.Wildcard }.Add)
                || !new[] { read, apply, project, extend, merge }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasOrdinaryClosedTryTarget(add)
                || !ProveRecordShape(
                    localFunctions[(add.Function, 2)],
                    -1,
                    update.Name,
                    update.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif
                ))
            {
                return null;
            }

            return new(
                fold,
                callback,
                entry,
                new(read, apply),
                new(project, extend),
                add,
                selected,
                previous,
                merge,
                tag
            );
        }

        private void EmitStateExtension(StateExtension plan)
        {
            var at = EmitBranchCall(plan.Project, location);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Extend, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private void EmitStatePush(
            StatePush plan,
            StateGate gate,
            int width,
            int field,
            bool shared,
            int unchanged,
            int present
        )
        {
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 5);
            owner.EmitClosureHeap(0, shared ? 4 : 2, 1);
            EmitFrameInitialization(0, 2);
            if (shared)
            {
                SaveOutgoingX(3, 2);
            }
            else
            {
                owner.EmitTuplePart(
                    0,
                    field,
                    2,
                    XRegisterTag,
                    YRegisterTag
                );
            }
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.EmitDeclaredFunctionReference(plan.Reference, plan.Entry, 0);
            owner.MoveRegister(
                shared ? XRegisterTag : YRegisterTag,
                shared ? 3 : 2,
                XRegisterTag,
                2
            );
            owner.EmitConstant(Nil.Value, 1);
            var at = EmitBranchCall(plan.Fold, location);
            SaveOutgoingX(0, 1);
            owner.EmitNilTest(XRegisterTag, 0, present);
            EmitStateGate(
                gate,
                YRegisterTag,
                3,
                0,
                unchanged,
                unchanged
            );
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(3, 2);
            EmitStateExtension(plan.Empty);

            Mark(unchanged);
            EmitUnchangedState(5);

            // On the nonempty edge the result of the projection replaces
            // the old state root only after the last use of the state.
            Mark(present);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(plan.Present.Project, at);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            at = EmitBranchCall(plan.Present.Extend, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(plan.Add, at);
            owner.EmitTuplePart(
                0,
                plan.Value,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(plan.Merge, at);

            // Reserve the continuation tuple, both updated records and
            // the returned pair before reading the final saved field.
            EmitOwnedRecordHeap(6 + gate.Width + 1 + width + 1 + 3, 1);
            owner.EmitTuplePart(
                3,
                plan.Saved,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 5, 1);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitStackRecordUpdateTo(
                gate.Width,
                3,
                0,
                false,
                (plan.Value, XRegisterTag, 0, 0),
                (plan.Saved, XRegisterTag, 1, TupleTypeBits)
            );
            EmitStackRecordUpdateTo(
                width,
                4,
                1,
                true,
                (field, AtomTag, 0, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
        }

        private sealed record StateArm(int Field, StateExtension? Extension, StatePush? Push);

        private bool TryEmitGuardedStateTraversal(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable initial],
                    Body: Expr.Tuple { Items: var fallback }
                }
                || !DistinctBindings(item, initial) || !MatchesVariables(fallback, item, initial)
                || function.Clauses[^2] is not { Patterns: [_, Erlang.Pattern.Variable active] } last
                || ReadStateGate(last.Guard, active) is not { } gate || gate.Width >= RecordUpdateArityLimit
                || ReadStateLookup(last) is not { } lookup)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, StateArm>>();
            for (int i = 0; i < function.Clauses.Count - 2; i++)
            {
                if (function.Clauses[i] is not { Patterns: [var shape, Erlang.Pattern.Variable state] } row
                    || ReadEventRecord(shape) is not { Alias: { } alias, Fields.Count: 1 } node
                    || node.Count >= RecordUpdateArityLimit || !DistinctBindings(alias, state) || node.Fields.ContainsKey(state.Name))
                {
                    return false;
                }

                int field = node.Fields.Values.Single();
                StateArm arm;
                if (row.Guard is null && ReadStatePush(
                    row.Body,
                    node,
                    state,
                    gate
                ) is { } push)
                {
                    arm = new(field, null, push);
                }
                else if (ReadStateGate(row.Guard, state) == gate && row.Body is Expr.Tuple
                {
                    Items: [Expr.Variable original, Expr.Call
                    {
                        Arguments: [Expr.Call { Arguments: [Expr.Variable source] } project, Expr.Variable prior]
                    } apply]
                }
                    && original.Name == alias.Name && prior.Name == state.Name && node.Fields.ContainsKey(source.Name)
                    && TryResolveOrdinaryCallTarget(project, out _) && TryResolveOrdinaryCallTarget(apply, out _))
                {
                    arm = new(field, new(project, apply), null);
                }
                else
                {
                    return false;
                }

                if (!groups.TryGetValue(node.Count, out var byTag))
                {
                    byTag = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(node.Count, byTag);
                }

                if (!byTag.TryAdd(node.Tag, arm))
                {
                    return false;
                }
            }

            if (groups.Count < 2)
            {
                return false;
            }

            // Only read a common field before the tag switch when the arity
            // test dominates every use and every arm needs that field.
            var starts = new Dictionary<int, int>();
            var labels = new Dictionary<(int, Atom), (int Start, int Unchanged, int Present)>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts.Add(width, Label());
                foreach (var (tag, arm) in tags.Reverse())
                {
                    int start = tags.Count == 1 ? starts[width] : Label();
                    labels.Add((width, tag), arm.Push is null ? (start, 0, 0) : (start, Label(), Label()));
                }
            }

            int general = Label();
            int done = Label();
            int inspect = Label();
            int check = Label();
            int unchanged = Label();
            int disabled = Label();
            owner.EmitTupleArityDispatch(general, groups.Keys.Select(width => (width, starts[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(0, 0, 2);
                bool shared = tags.Count > 1 && tags.Values.Select(arm => arm.Field).Distinct().Count() == 1;
                if (shared)
                {
                    owner.EmitTuplePart(0, tags.First().Value.Field, 3);
                }

                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(2, tags.First().Key.Name, general);
                }
                else
                {
                    EmitAtomMatrixSelection(2, general, tags.Keys.Select(tag => (tag, labels[(width, tag)].Start)));
                }

                foreach (var (tag, arm) in tags.Reverse())
                {
                    var edge = labels[(width, tag)];
                    if (tags.Count > 1)
                    {
                        Mark(edge.Start);
                    }

                    if (arm.Push is { } push)
                    {
                        EmitStatePush(
                            push,
                            gate,
                            width,
                            arm.Field,
                            shared,
                            edge.Unchanged,
                            edge.Present
                        );
                        continue;
                    }

                    EmitStateGate(
                        gate,
                        XRegisterTag,
                        1,
                        2,
                        disabled,
                        general
                    );
                    EmitFrameAllocation(shared ? 4 : 2, 2);
                    SaveOutgoingX(1, 0);
                    SaveOutgoingX(0, 1);
                    if (shared)
                    {
                        owner.MoveToX0(XRegisterTag, 3);
                    }
                    else
                    {
                        owner.EmitTuplePart(0, arm.Field, 0);
                    }
                    EmitStateExtension(arm.Extension!);
                }
            }

            Mark(general);
            EmitStateGate(
                gate,
                XRegisterTag,
                1,
                2,
                disabled,
                disabled
            );
            EmitStateLookup(
                lookup,
                done,
                inspect,
                check,
                unchanged,
                disabled
            );

            return true;
        }

        private sealed record RestoreFields(
            int StateWidth,
            Atom StateTag,
            int Payload,
            Atom PayloadTag,
            int PayloadWidth,
            int Input,
            int Keys,
            Expr.Call Take,
            Expr.Call Combine,
            Expr.Call Restore,
            int FirstSlot,
            int SecondSlot,
            int FirstIndex,
            int SecondIndex,
            int Destination,
            int ValueType
        );

        private RestoreFields? ReadRestoreFields(EventRecord node, Erlang.Pattern state, Expr body)
        {
            if (node.Alias is null || body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable updated, Erlang.Pattern.Variable values] },
                        Value: Expr.Call { Arguments: [Expr.Variable keys, Expr.Variable prior] } take
                    },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable output,
                        Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable result] } combine
                    },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable final, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.RecordUpdate
                            {
                                Value: Expr.Variable next,
                                Fields: [{ Value: Expr.Variable first } a, { Value: Expr.Variable second } b]
                            } edit
                ]
                        } restore
                    },
                Expr.Tuple
                    {
                        Items: [Expr.RecordUpdate
                        {
                            Value: Expr.Variable original,
                            Fields: [{ Value: Expr.Variable replacement } changed]
                        } update, Expr.Variable returned]
                    }
            ]
                }
                || edit.Arity >= RecordUpdateArityLimit || a.Index >= b.Index
                || ReadSelectedRecordAlias(state, edit.Name, edit.Arity) is not { } root
                || ReadEventRecord(root.Item) is not { Alias: null } payload
                || !DistinctBindings(
                    node.Alias,
                    root.State,
                    updated,
                    values,
                    output,
                    final
                )
                || new[] { node.Alias, root.State, updated, values, output, final }.Any(v => payload.Fields.ContainsKey(v.Name))
                || !payload.Fields.TryGetValue(keys.Name, out int keySlot) || !payload.Fields.TryGetValue(input.Name, out int source)
                || !payload.Fields.TryGetValue(first.Name, out int left) || !payload.Fields.TryGetValue(second.Name, out int right)
                || prior.Name != root.State.Name || result.Name != values.Name || next.Name != updated.Name
                || original.Name != node.Alias.Name || returned.Name != final.Name || replacement.Name != output.Name
                || update.Name != node.Tag.Name || update.Arity != node.Count || !HasOrdinaryClosedTryTarget(take)
                || !HasOrdinaryClosedTryTarget(combine) || !HasOrdinaryClosedTryTarget(restore)
                || !HasFixedTupleCallResult(take, 2)
                || !ProveRecordShape(
                    localFunctions[(take.Function, 2)],
                    -1,
                    edit.Name,
                    edit.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif,
                    resultField: 0
                ))
            {
                return null;
            }

            bool map = localFunctions[(combine.Function, 2)].Clauses.All(row => row.Body is Expr.Call
            { Module: MapModuleNames.Module, Function: MapModuleNames.Merge, DynamicRemote: false, Arguments.Count: 2 });

            return new(
                edit.Arity,
                Term.A(edit.Name),
                root.Field,
                payload.Tag,
                payload.Count,
                source,
                keySlot,
                take,
                combine,
                restore,
                left,
                right,
                a.Index,
                b.Index,
                changed.Index,
                map ? MapTypeBits : 0
            );
        }

        private bool TryEmitRecordRestoration(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable initial],
                    Body: Expr.Tuple { Items: var fallback }
                }
                || !DistinctBindings(item, initial) || !MatchesVariables(fallback, item, initial))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, (RestoreFields? Fields, Expr.Call Call)>>();
            bool nested = false;
            for (int i = 0; i < function.Clauses.Count - 1; i++)
            {
                if (function.Clauses[i] is not { Guard: null, Patterns: [var shape, var state] } clause
                    || ReadEventRecord(shape) is not { Alias: { } alias, Fields.Count: 0 } node
                    || node.Count >= RecordUpdateArityLimit)
                {
                    return false;
                }
                RestoreFields? fields = null;
                if (state is not Erlang.Pattern.Variable)
                {
                    fields = ReadRestoreFields(node, state, clause.Body);
                    if (fields is null || ++i >= function.Clauses.Count - 1
                        || function.Clauses[i] is not { Guard: null, Patterns: [var retryShape, var retryState] } retry
                        || ReadEventRecord(retryShape) is not { Alias: { } other, Fields.Count: 0 } alternate
                        || alternate.Count != node.Count || !alternate.Tag.Equals(node.Tag))
                    {
                        return false;
                    }
                    nested = true;
                    alias = other;
                    state = retryState;
                    clause = retry;
                }

                if (state is not Erlang.Pattern.Variable argument || !DistinctBindings(argument, alias)
                    || clause.Body is not Expr.Tuple
                    {
                        Items: [Expr.Variable original,
                        Expr.Call { Arguments: [Expr.Variable source] } invoke]
                    }
                    || original.Name != alias.Name || source.Name != argument.Name || !HasOrdinaryClosedTryTarget(invoke))
                {
                    return false;
                }
                if (!groups.TryGetValue(node.Count, out var tags))
                {
                    tags = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(node.Count, tags);
                }
                if (!tags.TryAdd(node.Tag, (fields, invoke)))
                {
                    return false;
                }
            }

            if (!nested || groups.Count < 2)
            {
                return false;
            }

            // A nested mismatch resumes the next clause of the same tag.
            // A failed outer tag test instead resumes the general fallback.
            var starts = new Dictionary<int, int>();
            var labels = new Dictionary<(int, Atom), (int Start, int Retry)>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts.Add(width, Label());
                foreach (var (tag, arm) in tags.Reverse())
                {
                    int start = tags.Count == 1 ? starts[width] : Label();
                    labels.Add((width, tag), (start, arm.Fields is null ? start : Label()));
                }
            }

            int otherNode = Label();
            owner.EmitTupleArityDispatch(otherNode, groups.Keys.Select(width => (width, starts[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(0, 0, 2);
                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(2, tags.First().Key.Name, otherNode);
                }
                else
                {
                    EmitAtomMatrixSelection(2, otherNode, tags.Keys.Select(tag => (tag, labels[(width, tag)].Start)));
                }

                foreach (var (tag, arm) in tags.Reverse())
                {
                    var (start, retry) = labels[(width, tag)];
                    if (tags.Count > 1)
                    {
                        Mark(start);
                    }
                    if (arm.Fields is { } fields)
                    {
                        EmitRestoredRecord(fields, width, retry);
                        Mark(retry);
                    }

                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitBranchCall(arm.Call, location);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                }
            }

            Mark(otherNode);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitRestoredRecord(RestoreFields fields, int width, int retry)
        {
            owner.EmitRecordTest(
                retry,
                XRegisterTag,
                1,
                fields.StateTag,
                fields.StateWidth
            );
            owner.EmitTuplePart(1, fields.Payload, 2);
            owner.EmitRecordTest(
                retry,
                XRegisterTag,
                2,
                fields.PayloadTag,
                fields.PayloadWidth
            );
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, fields.Keys, 0);
            var at = EmitBranchCall(fields.Take, location);
            owner.EmitTuplePart(
                0,
                0,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(
                1,
                fields.Input,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(fields.Combine, at);
            EmitOwnedRecordHeap(fields.StateWidth + 1, 1);
            owner.EmitTuplePart(
                1,
                fields.FirstSlot,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                fields.SecondSlot,
                2,
                YRegisterTag
            );
            EmitStackRecordUpdateTo(
                fields.StateWidth,
                0,
                1,
                false,
                (fields.FirstIndex, XRegisterTag, 1, 0),
                (fields.SecondIndex, XRegisterTag, 2, 0)
            );
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(fields.Restore, at);
            EmitOwnedRecordHeap(width + 1 + 3, 1);
            EmitStackRecordUpdateTo(
                width,
                1,
                1,
                true,
                (fields.Destination, YRegisterTag, 0, fields.ValueType)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }

        private sealed record DispatchState(
            EventRecord Record,
            string Name,
            int Flag,
            Atom? Value
        )
        {
            internal int Index(Expr.Variable value) => Record.Fields.GetValueOrDefault(value.Name, -1);

            internal bool SameShape(DispatchState other) => Record.Tag.Equals(other.Record.Tag) && Record.Count == other.Record.Count;

            internal bool Has(string name) => Name == name || Record.Fields.ContainsKey(name);

            internal bool IsUpdate(Expr.RecordUpdate update) => update.Value is Expr.Variable variable && variable.Name == Name
                && update.Name == Record.Tag.Name && update.Arity == Record.Count;
        }

        // Split a product column into its projections and at most one literal
        // test. Reject aliases that impose an additional equality constraint.
        private static DispatchState? ReadDispatchState(Erlang.Pattern pattern, int count)
        {
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var state, out var record)
                || IsWildcard(state) || record is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count >= RecordUpdateArityLimit)
            {
                return null;
            }

            int flag = -1;
            Atom? value = null;
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                {
                    continue;
                }

                if (value is null && tuple.Items[i] is Erlang.Pattern.Literal { Value: Atom literal })
                {
                    flag = i;
                    value = literal;
                }
                else if (tuple.Items[i] is not Erlang.Pattern.Variable field || field.Name == state.Name || !fields.TryAdd(field.Name, i))
                {
                    return null;
                }
            }

            return fields.Count == count ? new(
                new EventRecord(
                    tag,
                    tuple.Items.Count,
                    state,
                    fields
                ),
                state.Name,
                flag,
                value
            ) : null;
        }

        private bool TryEmitNestedRecordAlternatives(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [var initial], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Variable assigned } field] } update
                },
                { Guard: null, Patterns: [var raw], Body: Expr.Variable unwrapped }]
                || ReadDispatchState(initial, 0) is not { Value: { } atom } state || state.Name != same.Name
                || !TryReadPatternAlias(alias, out var record, out var shape) || !DistinctBindings(record)
                || source.Name != record.Name || assigned.Name == record.Name || field.Index != state.Flag
                || update.Name != state.Record.Tag.Name || update.Arity != state.Record.Count
                || ReadAlternative(shape, assigned) is not { } replace || ReadAlternative(raw, unwrapped) is not { } extract
                || replace.Equals(extract))
            {
                return false;
            }

            int change = Label();
            int result = Label();
            int scalar = Label();
            EmitStateShape(state, failure, 0);
            owner.EmitTuplePart(0, state.Flag, 1);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitMembershipSelect(
                2,
                failure,
                new[] { (replace, change), (extract, result) }
                .OrderBy(item => item.Item1, AtomDispatchOrder).Select(item => ((Term)item.Item1, item.Item2))
            );

            Mark(change);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                0,
                0,
                [(state.Flag, XRegisterTag, 1, null)]
            );
            owner.instructions.WriteByte(Return);
            Mark(result);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(scalar);
            EmitExactInput(1, atom, failure);
            owner.instructions.WriteByte(Return);

            return true;

            Atom? ReadAlternative(Erlang.Pattern pattern, Expr.Variable bound)
            {
                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, ..] } tuple
                    || !name.Equals(state.Record.Tag) || tuple.Items.Count != state.Record.Count
                    || tuple.Items.Where((_, index) => index != 0 && index != state.Flag).Any(p => !IsEffectWildcard(p))
                    || tuple.Items[state.Flag] is not Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value]
                    }
                    || IsWildcard(value) || value.Name != bound.Name)
                {
                    return null;
                }

                return key;
            }
        }

        private bool TryEmitCarriedMapValue(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, var alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable counter, Value: var lookup },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable name,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.ListToAtom, Arguments: [
                                Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                    Right: Expr.Call
                                    {
                                        Function: AutoImportNames.IntegerToList,
                                        Arguments: [Expr.Variable number]
                                    } format
                                }
                            ]
                            } convert
                        },
                        Expr.Call
                        {
                            Function: AutoImportNames.Put, Arguments: [Expr.Literal slot,
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable prior,
                                Right: Expr.Literal { Value: Integer delta }
                            } add]
                        } store,
                        Expr.Tuple
                        {
                            Items: [Expr.Variable returned,
                            Expr.RecordUpdate
                            {
                                Fields: [
                                {
                                    Value: Expr.Call
                                    {
                                        Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                                        Arguments: [Expr.Variable index, Expr.Variable inserted, Expr.Variable table]
                                    } put
                                } changed]
                            } update]
                        }
                    ]
                    }
                }]
                || ReadDispatchState(alias, 1) is not { Value: null } state
                || !DistinctBindings(key, counter, name) || state.Has(key.Name) || state.Has(counter.Name) || state.Has(name.Name)
                || !state.IsUpdate(update) || state.Index(table) != changed.Index || key.Name != index.Name
                || name.Name != inserted.Name || returned.Name != name.Name || number.Name != counter.Name || prior.Name != counter.Name
                || ReadStaticDictionaryKey(lookup) is not { } source || !slot.Value.Equals(source)
                || !owner.ResolvesErlangBif(format) || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(store))
            {
                return false;
            }

            var heads = new Stack<Term>();
            Term tail = prefix.Value;
            while (tail is Cons cell)
            {
                heads.Push(cell.Head);
                tail = cell.Tail;
            }
            if (tail is not Nil || heads.Count == 0)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                1,
                update.Name,
                update.Arity
            ))
            {
                EmitStateShape(state, failure, 1);
            }
            else
            {
                owner.freshRecordConsumers.Add((function.Name, function.Arity));
            }

            // The counter is consumed by the addition. Its slot then carries
            // the converted value, while the record outlives both calls.
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitDictionaryLookup(0, source, destinationTag: YRegisterTag);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(format, location);
            EmitOwnedRecordHeap(ConsHeapWords * heads.Count, 1);
            foreach (var head in heads)
            {
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
            }
            at = EmitBranchCall(convert, at);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(source, 0);
            at = EmitBranchCall(store, at);

            owner.EmitTuplePart(
                1,
                changed.Index,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            EmitBranchCall(put, at);
            EmitOwnedRecordHeap(update.Arity + 1 + 3, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                true,
                (changed.Index, XRegisterTag, 0, MapTypeBits)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitSharedRecordLookup(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, var alias],
                        Body: Expr.Case
                        {
                            Value: Expr.Call query, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key]
                                }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Variable table, Clauses: [
                                    {
                                        Guard: null, Patterns: [MapPattern
                                        {
                                            Fields: [
                                                { Key: Expr.Variable probe, Value: Erlang.Pattern.Literal marker }]
                                        }],
                                        Body: Expr.Call
                                        {
                                            Module: null, DynamicRemote: false,
                                            Arguments: [Expr.Variable requested, Expr.Variable stateArg]
                                        } create
                                    },
                                    {
                                        Guard: null, Patterns: [MapPattern
                                        {
                                            Fields: [
                                                { Key: Expr.Variable repeated, Value: Erlang.Pattern.Variable value }]
                                        }],
                                        Body: Expr.Tuple { Items: [Expr.Variable result, Expr.Variable unchanged] }
                                    },
                                    { Guard: null, Patterns: [MapPattern { Fields.Count: 0 }], Body: Expr.Literal missing }
                            ]
                                } lookup
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Body: Expr.Literal fallback }
                    ]
                        }
                    }]
                || ReadDispatchState(alias, 1) is not { Value: null } state || state.Index(table) < 1
                || !DistinctBindings(
                    first,
                    second,
                    key,
                    value
                )
                || state.Has(first.Name) || state.Has(second.Name) || state.Has(key.Name) || state.Has(value.Name)
                || probe.Name != key.Name || repeated.Name != key.Name || requested.Name != key.Name
                || stateArg.Name != state.Name || unchanged.Name != state.Name || result.Name != value.Name
                || !missing.Value.Equals(fallback.Value) || !HasOrdinaryClosedTryTarget(create)
                || ReadEntryCall(query, [first.Name, second.Name]) is not { } selector
                || !HasClosedLocalAtomTupleResult(query, other) || !HasExactAtomOrTaggedTupleResult(selector, tag, 2))
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                2,
                state.Record.Tag.Name,
                state.Record.Count
            ))
            {
                EmitStateShape(state, failure, 2);
            }
            else
            {
                owner.recordRelays.Add((function.Name, function.Arity));
            }

            // Both map patterns use the same key. The first test is a
            // value refinement. Only the absent edge joins the outer fallback.
            int present = Label();
            int absent = Label();
            int invalid = Label();
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            if (query.Arguments is [Expr.Variable left, var seed, Expr.Variable right, var bound]
                && left.Name == second.Name && right.Name == first.Name
                && TryFoldSourceConstant(seed, out var initial) && TryFoldSourceConstant(bound, out var limit))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(limit, 3);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(initial, 1);
                EmitBranchCall(query, location);
            }
            else
            {
                EmitEntryCall(selector);
            }
            EmitTakeTest(absent);
            owner.EmitTuplePart(
                0,
                state.Index(table),
                1,
                YRegisterTag
            );
            EmitMapTypeTest(1, invalid);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(GetMapElements, LabelTag, absent);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            if (OnlyConsPayloads(query))
            {
                owner.EmitTypedRegister(0, ConsTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Operand(XRegisterTag, 1);
            EmitExactInput(1, marker.Value, present);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(entries[(create.Function, 2)], 2, 1);

            Mark(present);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(invalid);
            owner.EmitLine(CaseSourceLocation(lookup) ?? location);
            owner.Op(CaseEnd, XRegisterTag, 1);

            return true;
        }

        private bool OnlyConsPayloads(Expr.Call root)
        {
            var visited = new HashSet<(string, int)>();
            bool found = false;

            return Visit(root) && found;

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Literal { Value: Atom }:
                        return true;
                    case Expr.Tuple { Items: [_, Expr.List { Items.Count: > 0 } or Expr.Literal { Value: Cons }] }:
                        found = true;

                        return true;
                    case Expr.Case choice:
                        return choice.Clauses.All(row => Visit(row.Body));
                    case Expr.Sequence { Items: [.., var result] }:
                        return Visit(result);
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var key = (call.Function, call.Arguments.Count);

                        return !owner.IsDeclaredNative(key) && localFunctions.TryGetValue(key, out var target)
                            && (!visited.Add(key) || target.Clauses.All(row => Visit(row.Body)));
                    default:
                        return false;
                }
            }
        }

        private bool TryEmitRecordDefaultChoice(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var alias],
                        Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable field] } test } choice
                    }]
                || ReadDispatchState(alias, 1) is not { Value: null } state || state.Index(field) < 1
                || IsWildcard(input) || state.Has(input.Name) || input.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(test, out _) || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.RecordUpdate
                {
                    Fields: [
                    { Value: Expr.Tuple { Items: [var wrap, Expr.RecordAccess { Value: Expr.Variable parent } access] } } changed]
                } update
                || !state.IsUpdate(update) || parent.Name != state.Name || access.Name != update.Name || access.Arity != update.Arity
                || access.Index != changed.Index || !TryFoldSourceConstant(wrap, out var tag))
            {
                return false;
            }

            // An actual argument is evaluated before entering the inlined
            // constructor. A field expression stays in declaration order.
            Erlang.Pattern.Variable? binding = null;
            Expr? prepared = null;
            if (no is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var value }, var body] })
            {
                if (IsWildcard(variable) || state.Has(variable.Name) || variable.Name == input.Name)
                {
                    return false;
                }

                binding = variable;
                prepared = value;
                no = body;
            }

            if (no is not Expr.RecordConstruction { Wildcard: null } construction)
            {
                return false;
            }

            var fields = RecordExpressions.Create(construction).Items;
            var constants = new Term?[fields.Count];
            int pair = -1;
            int result = -1;
            Expr.Call? create = null;
            Term? label = null;
            for (int index = 0; index < fields.Count; index++)
            {
                var expression = fields[index];
                if (expression is Expr.Call { Arguments.Count: 0 } call && create is null && TryResolveOrdinaryCallTarget(call, out _))
                {
                    create = call;
                    result = index;
                }
                else if (TryFoldSourceConstant(expression, out var constant))
                {
                    constants[index] = constant;
                }
                else
                {
                    if (pair >= 0 || binding is not null && (expression is not Expr.Variable use || use.Name != binding.Name)
                        || (prepared ?? expression) is not Expr.Tuple { Items: [var key, Expr.Variable baseRecord] }
                        || baseRecord.Name != state.Name || !TryFoldSourceConstant(key, out label))
                    {
                        return false;
                    }
                    pair = index;
                }
            }

            if (create is null || label is null)
            {
                return false;
            }

            int modify = Label();
            int reset = Label();
            int invalid = Label();
            EmitStateShape(state, failure, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(1, state.Index(field), 1);
            var at = EmitBranchCall(test, location);
            EmitBooleanSelector(modify, reset, invalid);
            EmitOwnedRecordHeap(update.Arity + 1 + 3, 0);
            owner.EmitTuplePart(
                0,
                changed.Index,
                0,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(changed.Index, XRegisterTag, 0, null)],
                operandType: TupleTypeBits,
                forceCopy: true
            );
            owner.EmitFrameReturn(1);

            Mark(reset);
            bool early = prepared is not null || pair < result;
            if (early)
            {
                EmitOwnedRecordHeap(3, 0);
                EmitPair(YRegisterTag, 0);
            }

            EmitBranchCall(create, at);
            EmitOwnedRecordHeap(fields.Count + 1 + (early ? 0 : 3), 1);
            if (!early)
            {
                EmitPair(XRegisterTag, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            for (int index = 0; index < fields.Count; index++)
            {
                if (index == pair)
                {
                    owner.Operand(early ? YRegisterTag : XRegisterTag, early ? 0 : 1);
                }
                else if (index == result)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(constants[index]!);
                }
            }
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void EmitPair(int destination, int register)
            {
                owner.EmitTupleHeader(destination, 2, register);
                owner.LiteralOperand(label);
                owner.Operand(YRegisterTag, 0);
            }
        }

        private sealed record StateInvocation(
            Expr.Call Call,
            Atom Member,
            int Receiver,
            int Data
        );

        private StateInvocation? ReadStateInvocation(Expr.Call call, DispatchState state, params Erlang.Pattern.Variable[] parameters)
        {
            if (ReadFixedApply(call) is not { Module: Expr.Variable receiver, Function: Expr.Literal { Value: Atom member } } apply
                || apply.Arguments.Count != parameters.Length + 1 || apply.Arguments[^1] is not Expr.Variable data
                || !MatchesVariables(apply.Arguments.SkipLast(1).ToArray(), parameters)
                || !DistinctBindings(parameters) || parameters.Any(p => state.Has(p.Name))
                || state.Index(receiver) < 1 || state.Index(data) <= state.Index(receiver))
            {
                return null;
            }

            return new(
                call,
                member,
                state.Index(receiver),
                state.Index(data)
            );
        }

        private sealed record UpdatedReply(
            Atom Tag,
            Term[] Prefix,
            int Field,
            int Width,
            bool ReturnsValue
        );

        private static UpdatedReply? ReadUpdatedReply(Clause row, DispatchState state, params Erlang.Pattern.Variable[] inputs)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, .., Erlang.Pattern.Variable next]
                    } tuple],
                    Body: Expr.Tuple
                    {
                        Items: [_, .., Expr.RecordUpdate
                        {
                            Fields: [
                            { Value: Expr.Variable updated } change]
                        } update]
                    } result
                }
                || !state.IsUpdate(update) || next.Name != updated.Name || state.Has(next.Name)
                || !DistinctBindings([.. inputs, next]) || tuple.Items.Count is not (2 or 3))
            {
                return null;
            }

            bool returns = tuple.Items.Count == 3;
            if (returns && (tuple.Items[1] is not Erlang.Pattern.Variable reply || state.Has(reply.Name)
                || !DistinctBindings([.. inputs, next, reply]) || result.Items.Count < 3
                || result.Items[^2] is not Expr.Variable copy || copy.Name != reply.Name))
            {
                return null;
            }

            var prefix = ReadConstantArguments(result.Items.SkipLast(returns ? 2 : 1));

            return prefix is null ? null : new(
                tag,
                prefix,
                change.Index,
                update.Arity,
                returns
            );
        }

        private void EmitUpdatedReply(UpdatedReply row, int register, int live)
        {
            int arity = row.Prefix.Length + (row.ReturnsValue ? 2 : 1);
            EmitOwnedRecordHeap(row.Width + arity + 2, live);
            if (register == 0)
            {
                owner.EmitTuplePart(0, 1, 0);
            }

            EmitStackRecordUpdate(
                row.Width,
                0,
                true,
                (row.Field, XRegisterTag, register, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, arity);
            foreach (var term in row.Prefix)
            {
                owner.LiteralOperand(term);
            }
            if (row.ReturnsValue)
            {
                owner.Operand(XRegisterTag, 2);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        // Project the whole shared payload once, keeping the original result
        // in X0 until the last possible case_clause edge.
        private void EmitUpdatedChoice(
            UpdatedReply a,
            UpdatedReply b,
            int failure,
            int higher,
            int lower
        )
        {
            int width = a.ReturnsValue ? 3 : 2;
            for (int i = 0; i < width; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            if (AtomDispatchOrder.Compare(a.Tag, b.Tag) > 0)
            {
                (a, b) = (b, a);
            }

            owner.EmitAtomSelection(
                1,
                failure,
                a.Tag.Name,
                lower,
                b.Tag.Name,
                higher
            );
            Mark(higher);
            EmitUpdatedReply(b, width, width + 1);
            Mark(lower);
            EmitUpdatedReply(a, width, width + 1);
        }

        private void EmitStateShape(DispatchState state, int failure, int register)
        {
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                register,
                state.Record.Tag,
                state.Record.Count
            );
        }

        private void EmitStateEquality(int left, int right, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, left);
            owner.Operand(XRegisterTag, right);
        }

        private sealed record PairedInvocation(
            StateInvocation Target,
            Term[] Prefix,
            int Field,
            int Width
        );

        private PairedInvocation? ReadPairedInvocation(
            DispatchState state,
            Erlang.Pattern.Variable argument,
            Expr match,
            Expr body,
            params Erlang.Pattern.Variable[] extras
        )
        {
            if (match is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable reply, Erlang.Pattern.Variable next] },
                    Value: Expr.Call call
                }
                || body is not Expr.Tuple
                {
                    Items: [.., Expr.Variable kept, Expr.RecordUpdate
                    {
                        Fields: [
                        { Value: Expr.Variable updated } change]
                    } update]
                } result
                || !DistinctBindings(argument, reply, next) || !IndependentVariables(
                    extras,
                    argument,
                    reply,
                    next
                )
                || extras.Any(v => state.Has(v.Name)) || state.Has(next.Name) || state.Has(reply.Name)
                || !state.IsUpdate(update) || updated.Name != next.Name || reply.Name != kept.Name
                || ReadConstantArguments(result.Items.SkipLast(2)) is not { } prefix
                || ReadStateInvocation(call, state, argument) is not { } invocation)
            {
                return null;
            }

            return new(
                invocation,
                prefix,
                change.Index,
                update.Arity
            );
        }

        private BeamSourceLocation EmitPairedInvocation(PairedInvocation plan, int bad, BeamSourceLocation at)
        {
            var line = EmitPreparedApply(
                plan.Target.Call,
                2,
                null,
                at
            );
            owner.EmitTupleCheck(0, 2, bad);
            EmitOwnedRecordHeap(plan.Width + plan.Prefix.Length + 4, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitStackRecordUpdateTo(
                plan.Width,
                0,
                1,
                true,
                (plan.Field, XRegisterTag, 1, 0)
            );
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, plan.Prefix.Length + 2);
            foreach (var item in plan.Prefix)
            {
                owner.LiteralOperand(item);
            }
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);

            return line;
        }

        private bool TryEmitProjectedStateCall(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom read }, Erlang.Pattern.Variable ignoreRead, var getRecord],
                    Body: Expr.Tuple { Items: [var key, Expr.Variable field, Expr.Variable original] }
                },
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom constant }, Erlang.Pattern.Variable skip, Erlang.Pattern.Variable untyped],
                    Body: Expr.Tuple { Items: [.., Expr.Variable unchanged] } literal
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom request },
                            Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable a,
                                Erlang.Pattern.Variable id, Erlang.Pattern.Variable b]
                        }]
                    }, Erlang.Pattern.Variable ignore, var equalRecord],
                    Body: Expr.Tuple { Items: [var tag, Expr.Call transform, Expr.Variable retained] }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom repeated },
                            Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d, Erlang.Pattern.Variable e,
                                Erlang.Pattern.Variable payload]
                        }]
                    }, Erlang.Pattern.Variable other, var differentRecord],
                    Body: Expr.Sequence { Items: [Expr.Call effect, var firstMatch, var firstResult] }
                },
                {
                    Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Variable ignored, var enabledRecord],
                    Body: Expr.Sequence { Items: [var secondMatch, var secondResult] }
                },
                {
                    Patterns: [Erlang.Pattern.Variable message, Erlang.Pattern.Variable from, var defaultRecord],
                    Body: Expr.Case { Value: Expr.Call apply, Clauses: var branches }
                }]
                || read.Equals(constant) || !request.Equals(repeated)
                || ReadDispatchState(getRecord, 1) is not { Value: null } getter || getter.Index(field) < 1
                || getter.Has(ignoreRead.Name) || original.Name != getter.Name || !TryFoldSourceConstant(key, out var readKey)
                || !IndependentVariables([skip], untyped) || IsWildcard(untyped) || unchanged.Name != untyped.Name
                || ReadConstantArguments(literal.Items.SkipLast(1)) is not { } prefix
                || ReadDispatchState(equalRecord, 1) is not { Value: null } same || retained.Name != same.Name
                || !same.Record.Fields.TryGetValue(id.Name, out int identity) || !DistinctBindings(input, id)
                || !IndependentVariables([a, b, ignore], input, id) || new[] { a, b, ignore, input }.Any(v => same.Has(v.Name))
                || !MatchesVariables(transform.Arguments, input) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !TryFoldSourceConstant(tag, out var transformed)
                || ReadDispatchState(differentRecord, 2) is not { Value: null } different
                || !TryResolveOrdinaryCallTarget(effect, out _) || ReadConstantArguments(effect.Arguments) is not [var x, var y, var z]
                || ReadPairedInvocation(
                    different,
                    payload,
                    firstMatch,
                    firstResult,
                    c,
                    d,
                    e,
                    other
                ) is not { } retry
                || ReadDispatchState(enabledRecord, 2) is not { Value: { } flag } enabled
                || ReadPairedInvocation(
                    enabled,
                    arg,
                    secondMatch,
                    secondResult,
                    ignored
                ) is not { } direct
                || ReadDispatchState(defaultRecord, 2) is not { Value: null } otherwise
                || ReadStateInvocation(
                    apply,
                    otherwise,
                    message,
                    from
                ) is not { } general
                || !new[] { same, different, enabled, otherwise }.All(getter.SameShape)
                || general.Receiver != direct.Target.Receiver || general.Data != direct.Target.Data
                || enabled.Flag <= general.Receiver || enabled.Flag >= general.Data)
            {
                return false;
            }

            var replies = branches.Select(row => ReadUpdatedReply(
                row,
                otherwise,
                message,
                from
            )).ToArray();
            if (replies.Length != 3 || replies.OfType<UpdatedReply>().Where(r => r.ReturnsValue).ToArray() is not [var left, var right]
                || left.Tag.Equals(right.Tag) || replies.OfType<UpdatedReply>().Where(r => !r.ReturnsValue).ToArray() is not [var pair])
            {
                return false;
            }

            int mismatch = Label();
            int atoms = Label();
            int upper = Label();
            int lower = Label();
            int common = Label();
            int alternate = Label();
            int triple = Label();
            int highReply = Label();
            int lowReply = Label();
            int single = Label();
            int badRetry = Label();
            int badDirect = Label();
            int invalid = Label();

            // The nested product retains the whole request until both tuple
            // tests pass. After that all remaining rows require the record.
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, common);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(request);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTupleCheck(3, 4, common);
            // The inequality edge consumes the payload in its live prefix.
            // Keep the checked read with the inner product, before the
            // sibling record test, through late guard scheduling.
            owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 3, 3, 4));
            owner.EmitTuplePart(3, 3, 4);
            EmitStateShape(same, failure, 2);
            owner.EmitTuplePart(2, identity, 0);
            owner.EmitTuplePart(3, 2, 1);
            EmitStateEquality(0, 1, mismatch);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(3, 0, 0);
            EmitBranchCall(transform, location);
            EmitOwnedRecordHeap(4, 1);
            EmitReply(transformed, YRegisterTag);
            owner.EmitFrameReturn(1);

            Mark(mismatch);
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(2, 1);
            owner.EmitConstant(y, 1);
            owner.EmitConstant(z, 2);
            owner.EmitConstant(x, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitTuplePart(
                1,
                retry.Target.Receiver,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                retry.Target.Data,
                1,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(retry.Target.Member, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            var retryLine = EmitPairedInvocation(retry, badRetry, at);

            Mark(atoms);
            bool readFirst = AtomDispatchOrder.Compare(read, constant) < 0;
            owner.EmitAtomSelection(
                0,
                common,
                readFirst ? read.Name : constant.Name,
                lower,
                readFirst ? constant.Name : read.Name,
                upper
            );
            Mark(upper);
            EmitScalar(!readFirst);
            Mark(lower);
            EmitScalar(readFirst);

            Mark(common);
            EmitStateShape(otherwise, failure, 2);
            owner.EmitTuplePart(2, general.Receiver, 3);
            owner.EmitTuplePart(2, enabled.Flag, 4);
            owner.EmitTuplePart(2, general.Data, 5);
            owner.EmitAtomTest(4, flag.Name, alternate);
            EmitFrameAllocation(6, 1);
            SaveOutgoingX(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitConstant(direct.Target.Member, 3);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            var directLine = EmitPairedInvocation(direct, badDirect, location);

            Mark(alternate);
            EmitFrameAllocation(6, 1);
            SaveOutgoingX(2, 0);
            owner.EmitConstant(general.Member, 4);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            var caseLine = EmitPreparedApply(
                apply,
                3,
                null,
                location
            );
            EmitPairOrTripleDispatch(invalid, single, triple);
            Mark(triple);
            EmitUpdatedChoice(
                left,
                right,
                invalid,
                highReply,
                lowReply
            );
            Mark(single);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, pair.Tag.Name, invalid);
            EmitUpdatedReply(pair, 0, 1);

            Mark(badRetry);
            owner.EmitLine(retryLine);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(badDirect);
            owner.EmitLine(directLine);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(invalid);
            EmitCaseEnd(caseLine);

            return true;

            void EmitReply(Term header, int source)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(header);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(source, source == YRegisterTag ? 0 : 2);
            }

            void EmitScalar(bool project)
            {
                if (project)
                {
                    EmitStateShape(getter, failure, 2);
                    EmitOwnedRecordHeap(4, 3);
                    owner.EmitTuplePart(2, getter.Index(field), 0);
                    EmitReply(readKey, XRegisterTag);
                }
                else
                {
                    EmitOwnedRecordHeap(prefix.Length + 2, 3);
                    owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1);
                    foreach (var term in prefix)
                    {
                        owner.LiteralOperand(term);
                    }
                    owner.Operand(XRegisterTag, 2);
                }

                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
        }

        private sealed record StateReport(Expr.Call Call, Term First, Term Second);

        private StateReport? ReadStateReport(Expr.Call call, params Erlang.Pattern.Variable[] arguments)
        {
            if (call.Arguments is not [var first, var second, Expr.List { Tail: null } list]
                || !TryResolveOrdinaryCallTarget(call, out _) || !MatchesVariables(list.Items, arguments)
                || !TryFoldSourceConstant(first, out var a) || !TryFoldSourceConstant(second, out var b))
            {
                return null;
            }

            return new(call, a, b);
        }

        private BeamSourceLocation EmitStateReport(StateReport report, int trim, BeamSourceLocation at)
        {
            owner.EmitConstant(report.Second, 1);
            if (trim != 0)
            {
                EmitRangeTrim(trim, 1);
            }

            owner.EmitConstant(report.First, 0);

            return EmitBranchCall(report.Call, at);
        }

        private static Term[]? ReadRetainedState(Expr expression, DispatchState state) =>
            expression is Expr.Tuple { Items: [.., Expr.Variable copy] } result && state.Name == copy.Name
                ? ReadConstantArguments(result.Items.SkipLast(1))
                : null;

        private bool TryEmitProjectedStateEvent(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom eventTag },
                            Erlang.Pattern.Variable id, Erlang.Pattern.Variable detail]
                    }, var enabled],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call log, Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable given] } renew,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                        Erlang.Pattern.Variable next, Erlang.Pattern.Variable data]
                                }], Guard: null,
                                Body: Expr.Sequence { Items: [_, .., Expr.Tuple { Items: [var result, Expr.RecordUpdate update] }] } effects
                            },
                            {
                                Patterns: [Erlang.Pattern.Variable error], Guard: null,
                                Body: Expr.Sequence { Items: [Expr.Call failed, var rejected] }
                            }]
                        }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom repeated },
                            Erlang.Pattern.Variable checkedId, Erlang.Pattern.Variable reason]
                    }, var disabled],
                    Body: Expr.Sequence { Items: [Expr.Call finish, var stopped] }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom another },
                            Erlang.Pattern.Variable otherId, Erlang.Pattern.Variable why]
                    }, var alternate],
                    Body: Expr.Tuple { Items: [var outer, Expr.Tuple { Items: [var inner, Expr.Variable cause] }, Expr.Variable kept] }
                },
                {
                    Patterns: [Erlang.Pattern.Variable message, var forward],
                    Body: Expr.Case { Value: Expr.Call invoke, Clauses: [var left, var right] }
                },
                { Patterns: [Erlang.Pattern.Variable ignored, var fallback], Body: var unchanged }]
                || !eventTag.Equals(repeated) || !eventTag.Equals(another)
                || ReadDispatchState(enabled, 2) is not { Value: { } yes } active
                || ReadDispatchState(disabled, 1) is not { Value: { } no } inactive || yes.Equals(no)
                || ReadDispatchState(alternate, 1) is not { Value: null } other
                || ReadDispatchState(forward, 2) is not { Value: { } flag } route
                || ReadDispatchState(fallback, 0) is not { Value: null } plain
                || !new[] { inactive, other, route, plain }.All(active.SameShape)
                || active.Flag != inactive.Flag || !active.Record.Fields.TryGetValue(id.Name, out int identity)
                || !inactive.Record.Fields.TryGetValue(checkedId.Name, out int match) || match != identity || active.Flag >= identity
                || !other.Record.Fields.TryGetValue(otherId.Name, out int extra) || !DistinctBindings(id, detail)
                || !DistinctBindings(checkedId, reason) || !DistinctBindings(otherId, why)
                || active.Has(detail.Name) || inactive.Has(reason.Name) || other.Has(why.Name) || plain.Has(ignored.Name)
                || kept.Name != other.Name || why.Name != cause.Name || !TryFoldSourceConstant(outer, out var wrapper)
                || !TryFoldSourceConstant(inner, out var nested) || !TryFoldSourceConstant(result, out var header)
                || given.Name != active.Name || !TryResolveOrdinaryCallTarget(renew, out _)
                || !DistinctBindings(detail, next, data) || !DistinctBindings(detail, error)
                || active.Has(next.Name) || active.Has(data.Name) || active.Has(error.Name)
                || !active.IsUpdate(update) || update.Fields.OrderBy(f => f.Index).ToArray() is not [
                { Value: Expr.Variable first } one, { Value: Expr.Variable second } two]
                || first.Name != next.Name || second.Name != data.Name
                || ReadStateReport(failed, error) is not { } failReport || ReadStateReport(finish, reason) is not { } endReport
                || ReadRetainedState(rejected, active) is not { } reject || ReadRetainedState(stopped, inactive) is not { } stop
                || ReadRetainedState(unchanged, plain) is not [var keep]
                || ReadStateInvocation(invoke, route, message) is not { } callback
                || ReadUpdatedReply(left, route, message) is not { ReturnsValue: false } a
                || ReadUpdatedReply(right, route, message) is not { ReturnsValue: false } b || a.Tag.Equals(b.Tag))
            {
                return false;
            }

            var address = active.Record.Fields.Single(field => field.Key != id.Name);
            if (ReadStateReport(log, detail, new Erlang.Pattern.Variable(address.Key)) is not { } begin
                || ReadProtectedRecordEffects(effects.Items.SkipLast(1), next, 0) is not { } actions)
            {
                return false;
            }

            int process = Label();
            int refused = Label();
            int terminate = Label();
            int compare = Label();
            int general = Label();
            int higher = Label();
            int lower = Label();
            int skip = Label();
            int invalid = Label();

            // On the common path the event itself is still a possible
            // callback argument. Keep both input registers until selection.
            owner.EmitRecordTest(
                general,
                XRegisterTag,
                0,
                eventTag,
                3
            );
            EmitStateShape(active, failure, 1);
            owner.EmitTuplePart(1, active.Flag, 2);
            owner.EmitTuplePart(1, identity, 3);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 2, 5);
            EmitAtomMatrixSelection(2, compare, new[] { (yes, process), (no, terminate) }.OrderBy(item => item.Item1, AtomDispatchOrder));

            Mark(process);
            EmitStateEquality(3, 4, compare);
            EmitFrameAllocation(6, 3, 2 * ConsHeapWords);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(1, address.Value, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 0, 2);
            var at = EmitStateReport(begin, 0, location);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(renew, at);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                refused,
                XRegisterTag,
                0,
                ok,
                3
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            foreach (var action in actions)
            {
                at = action(at);
            }

            EmitOwnedRecordHeap(update.Arity + 4, 0);
            owner.EmitTuplePart(
                1,
                2,
                0,
                YRegisterTag
            );
            EmitStackRecordUpdate(
                update.Arity,
                2,
                false,
                (one.Index, YRegisterTag, 0, 0),
                (two.Index, XRegisterTag, 0, 0)
            );
            EmitCallbackPair(header);
            owner.EmitFrameReturn(3);

            Mark(refused);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 2);
            EmitStateReport(failReport, 2, CallLocation(renew, location));
            EmitRetainedRecordReply(reject);

            Mark(terminate);
            EmitStateEquality(3, 4, compare);
            EmitFrameAllocation(6, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 5), null, 2);
            EmitStateReport(endReport, 0, location);
            EmitRetainedRecordReply(stop);

            Mark(compare);
            owner.EmitTuplePart(1, extra, 2);
            EmitStateEquality(2, 4, general);
            EmitOwnedRecordHeap(7, 6);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(nested);
            owner.Operand(XRegisterTag, 5);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(wrapper);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            Mark(general);
            EmitStateShape(route, failure, 1);
            owner.EmitTuplePart(1, route.Flag, 2);
            owner.EmitAtomTest(2, flag.Name, skip);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(1, callback.Receiver, 1);
            owner.EmitTuplePart(
                0,
                callback.Data,
                2,
                YRegisterTag
            );
            owner.EmitOrderedTailMoves([(1, 2), (2, 1)], [(3, callback.Member)]);
            EmitPreparedApply(
                invoke,
                2,
                null,
                location
            );
            owner.EmitTupleCheck(0, 2, invalid);
            EmitUpdatedChoice(
                a,
                b,
                invalid,
                higher,
                lower
            );
            Mark(skip);
            EmitStateEventResult(keep, 1, 0);
            Mark(invalid);
            EmitCaseEnd(null);

            return true;
        }

        private bool TryEmitSharedPairGuards(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [var first, var second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable ignored }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [var title,
                            Expr.List { Items: [Expr.Variable item, ..], Tail: null } details]
                        } report,
                            Expr.Call { Arguments: [var status] } finish]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: var result }]
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(result, out var done)
                || IsWildcard(value) || value.Name == ignored.Name || item.Name != value.Name
                || !TryFoldSourceConstant(title, out var name) || !TryFoldSourceConstant(status, out var reason)
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(finish, out var module, true)
                || ReadConstantArguments(details.Items.Skip(1)) is not { } fields
                || ReadRow(first) is not { } list || !IsUnaryEntryTest(list.Guard, AutoImportNames.IsList, list.Field)
                || ReadRow(second) is not
                {
                    Guard: Expr.Call
                    {
                        Function: AutoImportNames.IsFunction, Arguments: [
                    Expr.Variable target, Expr.Literal { Value: Integer arity }]
                    } check
                } callable
                || target.Name != callable.Field.Name || !owner.ResolvesErlangBif(check)
                || arity.Value < 0 || arity.Value >= FirstReservedXRegister)
            {
                return false;
            }

            // The tuple and first-field tests reject both clauses. The
            // second field is live until the last guard on that column.
            int retry = Label();
            int reject = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(1, 2, reject);
            owner.EmitTuplePart(1, 0, 2);
            owner.Op(IsAtom, LabelTag, reject);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(1, 1, 2);
            owner.Op(IsList, LabelTag, retry);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(list.Call, location);

            Mark(retry);
            owner.Op(IsFunctionWithArity, LabelTag, reject);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(arity);
            EmitPreparedTail(callable.Call, location);

            Mark(reject);
            EmitFrameAllocation(2, 0, ConsHeapWords);
            owner.Op(PutList, XRegisterTag, 1);
            owner.LiteralOperand(Term.List(fields));
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(name, 0);
            var at = EmitBranchCall(report, location);
            owner.EmitConstant(reason, 0);
            if (module is not null)
            {
                owner.EmitCallLine(finish, at);
            }
            EmitTerminalCallTail(
                finish,
                module,
                true,
                0
            );

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitConstant(done, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            (Expr Guard, Erlang.Pattern.Variable Field, Expr.Call Call)? ReadRow(Clause row)
            {
                if (row is not
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable key, Erlang.Pattern.Variable data]
                            }], Tail: Erlang.Pattern.Variable tail
                        }],
                        Body: Expr.Call call
                    }
                    || !DistinctBindings(key, data, tail) || !HasOrdinaryClosedTryTarget(call)
                    || !MatchesVariables(call.Arguments, tail) || PredicateConjuncts(guard).ToArray() is not [var common, var test]
                    || !IsUnaryEntryTest(common, AutoImportNames.IsAtom, key))
                {
                    return null;
                }

                return (test, data, call);
            }
        }

        private bool TryEmitRetainedTriples(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable line, Erlang.Pattern.Variable defs,
                        Erlang.Pattern.Variable env, Erlang.Pattern.Variable acc],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable first,
                            Erlang.Pattern.Variable start]
                                }, Value: Expr.Call parse
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable rest,
                            Erlang.Pattern.Variable end]
                                }, Value: Expr.Call read
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call combine }, Expr.Call tail]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    line,
                    defs,
                    env,
                    acc,
                    key,
                    first,
                    start,
                    value,
                    rest,
                    end,
                    updated
                )
                || !MatchesVariables(parse.Arguments, source, line) || !MatchesVariables(read.Arguments, first, start)
                || !MatchesVariables(
                    combine.Arguments,
                    key,
                    value,
                    line,
                    defs,
                    env,
                    acc
                )
                || !MatchesVariables(
                    tail.Arguments,
                    rest,
                    end,
                    defs,
                    env,
                    updated
                )
                || !TryResolveOrdinaryCallTarget(parse, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !HasOrdinaryClosedTryTarget(tail)
                || !HasFixedTupleCallResult(parse, 3) || HasFixedTupleCallResult(read, 3))
            {
                return false;
            }

            // Consume the first triple immediately. For the second one the
            // two trailing fields live across the combiner, so save one root
            // and delay those projections until its return.
            int bad = Label();
            EmitFrameAllocation(5, 6);
            EmitFrameInitialization(0, 2);
            for (int index = 4; index > 0; index--)
            {
                SaveOutgoingX(index, 6 - index);
            }

            var at = EmitBranchCall(parse, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var match = EmitBranchCall(read, at);
            SaveOutgoingX(0, 0);
            owner.EmitTupleCheck(0, 3, bad);
            owner.EmitTuplePart(0, 0, 1);
            for (int slot = 2; slot < 6; slot++)
            {
                ReloadOutgoingY(slot, 7 - slot);
            }

            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            EmitRangeTrim(3, 3);
            EmitBranchCall(combine, match);
            owner.EmitTuplePart(
                2,
                1,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                2,
                2,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            EmitTerminalCallTail(
                tail,
                null,
                true,
                3
            );

            Mark(bad);
            owner.EmitLine(match);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private int ProjectedListType(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return 0;
            }

            var producer = localFunctions[(call.Function, call.Arguments.Count)];
            if (producer.Clauses.All(c => c.Body is Expr.List { Items.Count: > 0 }))
            {
                return ConsTypeBits;
            }

            return producer.Clauses.All(c => ReturnsListOrFails(c.Body)) ? ProperListTypeBits : 0;

            bool ReturnsListOrFails(Expr expression) => expression switch
            {
                Expr.List { Tail: null } => true,
                Expr.Call { DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, Arguments.Count: 1 } => true,
                Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw or AutoImportNames.Error,
                    Arguments.Count: 1
                } stop => owner.ResolvesErlangBif(stop),
                Expr.Case decision => decision.Clauses.All(row => ReturnsListOrFails(row.Body)),
                Expr.Sequence { Items: [.., var last] } => ReturnsListOrFails(last),
                _ => false
            };
        }

        private bool TryEmitTaggedStream(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity < 2
                || function.Arity + 1 >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var alias], Tail: Erlang.Pattern.Variable rest }, ..],
                    Body: Expr.List
                    {
                        Items: [Expr.RecordUpdate
                        {
                            Fields: [
                            { Value: Expr.Call { Arguments: [Expr.Variable data, Expr.Variable context, ..] } transform } field]
                        } update],
                        Tail: Expr.Call recurse
                    }
                } changed,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable input], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.List { Items: [Expr.Variable copy], Tail: Expr.Call resume }
                } unchanged,
                { Guard: null, Patterns: [var empty, ..], Body: var result } end]
                || !IsEmptyListPattern(empty) || !IndependentVariables(end.Patterns.Skip(1)) || !IsNilExpression(result)
                || ReadDispatchState(alias, 2) is not { Value: null } shape || !shape.IsUpdate(update)
                || shape.Index(context) < 1 || shape.Index(data) <= shape.Index(context) || shape.Index(data) != field.Index
                || !TryResolveOrdinaryCallTarget(transform, out _) || input.Name != copy.Name || IsWildcard(input)
                || !ReadTransfer(
                    changed,
                    rest,
                    recurse,
                    out var parameters
                ) || !ReadTransfer(
                    unchanged,
                    tail,
                    resume,
                    out var other
                )
                || other.Any(p => p.Name == input.Name) || parameters.Any(p => shape.Has(p.Name))
                || !MatchesVariables(transform.Arguments.Skip(2).ToArray(), parameters.Skip(1).ToArray()))
            {
                return false;
            }

            int width = function.Arity;
            int skip = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                0
            );
            EmitStateShape(shape, skip, width);

            // Keep one root for the whole record, then overwrite its slot
            // with the updated value. Only that value spans the recursion.
            EmitFrameAllocation(width + 1, width + 1);
            SaveOutgoingX(width, 0);
            SaveOutgoingX(0, 1);
            for (int i = width - 1; i >= 1; i--)
            {
                SaveOutgoingX(i, width + 1 - i);
            }
            owner.EmitTuplePart(width, shape.Index(context), 1);
            owner.EmitTuplePart(width, shape.Index(data), 0);
            for (int i = width - 1; i >= 2; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    i + 1
                );
            }
            ReloadOutgoingY(width, 2);
            var at = EmitBranchCall(transform, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(field.Index, XRegisterTag, 0, null)],
                targetTag: YRegisterTag,
                operandType: ProjectedListType(transform)
            );
            for (int slot = 2; slot <= width; slot++)
            {
                ReloadOutgoingY(slot, width + 1 - slot);
            }
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                width
            );
            EmitRangeTrim(width, 1);
            Finish(recurse, at);

            Mark(skip);
            EmitFrameAllocation(width + 1, 1);
            SaveOutgoingX(width, 0);
            Finish(resume, location);

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            bool ReadTransfer(
                Clause row,
                Erlang.Pattern.Variable list,
                Expr.Call call,
                out Erlang.Pattern.Variable[] inputs
            )
            {
                inputs = [list, .. row.Patterns.Skip(1).OfType<Erlang.Pattern.Variable>()];

                return inputs.Length == function.Arity && DistinctBindings(inputs) && HasOrdinaryClosedTryTarget(call)
                    && call.Function == function.Name && MatchesVariables(call.Arguments, inputs);
            }

            void Finish(Expr.Call call, BeamSourceLocation previous)
            {
                EmitBranchCall(call, previous);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool HasOnlyEmptyTransfers(FunctionDefinition root, int column)
        {
            var visited = new HashSet<(string Name, int Arity, int Column)>();
            bool seeded = false;

            return Check(root, column) && seeded;

            bool Check(FunctionDefinition target, int index)
            {
                if (!CanEmitClosedTryTuple(target))
                {
                    return false;
                }
                if (!visited.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (IsNilExpression(call.Arguments[index]))
                    {
                        seeded = true;

                        return true;
                    }
                    if (call.Arguments[index] is not Expr.Variable variable
                        || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause)
                    {
                        return false;
                    }

                    int source = Array.FindIndex(
                        clause.Patterns.ToArray(),
                        item =>
                        item is Erlang.Pattern.Variable parameter && !IsWildcard(parameter) && parameter.Name == variable.Name
                    );

                    return source >= 0 && Check(caller, source);
                }
                );
            }
        }

        private const string UncheckedArityCallAtom = "unsafe";

        private bool TryEmitJoinedRecordContext(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable key, Erlang.Pattern.Variable input, Erlang.Pattern.Variable context,
                    Erlang.Pattern.Variable table, Erlang.Pattern.Variable record, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess access },
                        Expr.Case { Value: Expr.Call test } decision]
                    }
                }]
                || !ReadsField(access, record) || !MatchesVariables(test.Arguments, key, previous)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Call
                {
                    Arguments: [Expr.Variable errorContext, Expr.Tuple
                    {
                        Items: [
                    var title, Expr.List { Items: [Expr.Variable culprit], Tail: null }]
                    }]
                } abort
                || errorContext.Name != context.Name || culprit.Name != key.Name || !TryFoldSourceConstant(title, out var cause)
                || !HasOrdinaryClosedTryTarget(abort) || !TryResolveOrdinaryCallTarget(test, out _)
                || no is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable arg, Value: Expr.Call { Arguments: [Expr.Call prepare] } map },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call
                        {
                            Arguments: [var header, Expr.Variable item,
                        Expr.Variable parent]
                        } extend
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [{ Value: Expr.Call mutate } field]
                        } update
                    },
                    Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable handler]
                            }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result, Value: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: var callable, Body: Expr.Apply
                                            {
                                                Function: Expr.Variable fun,
                                                Arguments: [Expr.Variable x, Expr.Variable y, Expr.RecordAccess target]
                                            } apply
                                        },
                                        { Guard: var list, Body: Expr.Variable plain }]
                                    } branch
                                }, Expr.Call finish]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call
                                {
                                    Arguments: [Expr.Variable where, Expr.RecordAccess reporter, var description,
                                Expr.List { Tail: null, Items: [Expr.Variable name] }]
                                } report, var fallback]
                            }
                        }]
                    } choice]
                }
                || !DistinctBindings(
                    key,
                    input,
                    context,
                    table,
                    record,
                    acc,
                    previous,
                    arg,
                    updated,
                    next,
                    handler,
                    result
                )
                || prepare.Arguments.Count != 5 || !MatchesVariables(
                    prepare.Arguments.Take(4).ToArray(),
                    input,
                    context,
                    table,
                    record
                )
                || !IsNilExpression(prepare.Arguments[4]) || !HasOrdinaryClosedTryTarget(prepare)
                || !TryResolveOrdinaryCallTarget(map, out _) || !TryResolveOrdinaryCallTarget(extend, out _)
                || !TryResolveOrdinaryCallTarget(mutate, out _) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || !HasOrdinaryClosedTryTarget(finish)
                || !TryFoldSourceConstant(header, out var token) || item.Name != arg.Name || parent.Name != table.Name
                || original.Name != record.Name || update.Name != access.Name || update.Arity != access.Arity
                || field.Index != access.Index || !MatchesVariables(mutate.Arguments, key, previous)
                || !MatchesVariables(lookup.Arguments, key, table)
                || !IsUnaryEntryTest(callable, AutoImportNames.IsFunction, handler) || !IsUnaryEntryTest(list, AutoImportNames.IsList, handler)
                || fun.Name != handler.Name || plain.Name != handler.Name || x.Name != arg.Name || y.Name != context.Name
                || !ReadsField(target, next) || !ReadsField(reporter, next)
                || target.Name != access.Name || target.Arity != access.Arity || reporter.Name != access.Name || reporter.Arity != access.Arity
                || !MatchesVariables(
                    finish.Arguments,
                    result,
                    context,
                    updated,
                    next,
                    acc
                )
                || where.Name != context.Name || name.Name != key.Name || !TryFoldSourceConstant(description, out var message)
                || !TryFoldSourceConstant(fallback, out var alternative)
                || !HasProvenRecordInput(
                    function,
                    4,
                    access.Name,
                    access.Arity
                ))
            {
                return false;
            }

            // Forwarded constants need no slot. Reuse each consumed input
            // for its successor, keeping a single additional root for the
            // extracted field that crosses both recursive and external calls.
            bool empty = HasOnlyEmptyTransfers(function, 5);
            int live = empty ? function.Arity - 1 : function.Arity;
            int size = live + 1;
            int state = live - 4;
            int dictionary = live - 3;
            int position = live - 2;
            int value = live - 1;
            int stop = Label();
            int proceed = Label();
            int useList = Label();
            int join = Label();
            int absent = Label();
            int invalid = Label();
            int badResult = Label();
            int badCondition = Label();
            EmitFrameAllocation(live, size);
            for (int index = live - 1; index >= 0; index--)
            {
                SaveOutgoingX(index, live - index);
            }

            EmitSavedTupleField(
                XRegisterTag,
                4,
                access.Index,
                0
            );
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(test, location);
            EmitBooleanSelector(stop, proceed, badCondition);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, live), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(cause);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(position, 0);
            EmitTerminalCallTail(
                abort,
                null,
                true,
                size
            );

            Mark(proceed);
            ReloadOutgoingY(state, 3);
            ReloadOutgoingY(dictionary, 2);
            ReloadOutgoingY(position, 1);
            owner.EmitConstant(Nil.Value, 4);
            ReloadOutgoingY(value, 0);
            EmitFrameInitialization(value, live);
            at = EmitBranchCall(prepare, at);
            at = EmitBranchCall(map, at);
            SaveOutgoingX(0, value);
            ReloadOutgoingY(dictionary, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(token, 0);
            at = EmitBranchCall(extend, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(live, 2);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(mutate, at);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                state,
                state,
                [(field.Index, XRegisterTag, 0, null)],
                targetTag: YRegisterTag
            );
            ReloadOutgoingY(dictionary, 1);
            EmitFrameInitialization(dictionary, position);
            ReloadOutgoingY(live, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsTuple, LabelTag, absent);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                badResult,
                TupleTypeBits
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                live
            );
            owner.Op(IsFunction, LabelTag, useList);
            owner.Operand(YRegisterTag, live);
            owner.EmitTuplePart(
                state,
                target.Index,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(position, 1);
            ReloadOutgoingY(live, 3);
            ReloadOutgoingY(value, 0);
            EmitFrameInitialization(value, size);
            owner.EmitLine(new(choice.PreprocessorFile ?? location.File, apply.SourceLine));
            owner.Op(CallFunTyped, AtomTag, owner.Intern(UncheckedArityCallAtom));
            owner.Operand(BeamWire.UnsignedTag, apply.Arguments.Count);
            owner.EmitTypedRegister(apply.Arguments.Count, FunTypeBits);
            JumpTo(join);

            Mark(useList);
            owner.Op(IsList, LabelTag, invalid);
            owner.Operand(YRegisterTag, live);
            ReloadOutgoingY(live, 0);
            Mark(join);
            ReloadOutgoingY(0, 2);
            if (!empty)
            {
                ReloadOutgoingY(1, 4);
            }
            ReloadOutgoingY(state, 3);
            if (empty)
            {
                owner.EmitConstant(Nil.Value, 4);
            }
            ReloadOutgoingY(position, 1);
            EmitTerminalCallTail(
                finish,
                null,
                true,
                size
            );

            Mark(absent);
            EmitExactInput(0, missing, badResult);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, live), null, 3);
            owner.EmitTuplePart(
                state,
                reporter.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(message, 2);
            ReloadOutgoingY(position, 0);
            EmitRangeTrim(size, 0);
            EmitBranchCall(report, at);
            owner.EmitConstant(alternative, 0);
            owner.EmitFrameReturn(0);

            Mark(invalid);
            owner.EmitLine(new(branch.PreprocessorFile ?? location.File, branch.SourceLine));
            owner.instructions.WriteByte(IfEnd);
            EmitBooleanCaseFailure(badResult, CaseSourceLocation(choice));
            EmitBooleanCaseFailure(badCondition, CaseSourceLocation(decision));

            return true;
        }

        private sealed record StateEvent(
            Clause Row,
            Erlang.Pattern.Tuple Pattern,
            Erlang.Pattern.Variable? Alias,
            Erlang.Pattern.Variable State,
            EventRecord? Record
        );

        private static Term? ReadStateEventResult(Expr body, Erlang.Pattern.Variable state) =>
            body is Expr.Tuple { Items: [Expr.Literal key, Expr.Variable same] } && state.Name == same.Name ? key.Value : null;

        private void EmitStateEventResult(Term key, int slot, int frame)
        {
            EmitOwnedRecordHeap(3, frame == 0 ? 2 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(frame == 0 ? XRegisterTag : YRegisterTag, slot);
            if (frame == 0)
            {
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(frame);
            }
        }

        private static bool ReadsEventField(Expr.RecordAccess field, EventRecord record, Erlang.Pattern.Variable state) =>
            field.Value is Expr.Variable input && input.Name == state.Name && field.Name == record.Tag.Name
                && field.Arity == record.Count && field.Index > 0 && field.Index < record.Count;

        private Action? PlanEventUpdate(StateEvent row, Expr body, RecordUpdateField? computed = null)
        {
            if (row.Record is not { } record || body is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal prefix, Expr.RecordUpdate { Value: Expr.Variable old } update]
                }
                || old.Name != row.State.Name || update.Name != record.Tag.Name || update.Arity != record.Count
                || update.Arity >= RecordUpdateArityLimit || update.Fields.Count == 0)
            {
                return null;
            }

            var fields = new SortedDictionary<int, Action>();
            foreach (var item in update.Fields)
            {
                if (item.Index <= 0 || item.Index >= update.Arity || fields.ContainsKey(item.Index))
                {
                    return null;
                }
                if (ReferenceEquals(item, computed))
                {
                    fields.Add(item.Index, () => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(item.Value, out var value))
                {
                    fields.Add(item.Index, () => owner.LiteralOperand(value));
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                EmitOwnedRecordHeap(update.Arity + 4, computed is null ? 0 : 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(fields.Count == 1 ? ReuseRecordUpdateHint : CopyFreshRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2 * fields.Count);
                foreach (var (index, field) in fields)
                {
                    owner.Operand(BeamWire.UnsignedTag, index + 1);
                    field();
                }
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private bool PlanEventFallback(
            CursorFlow flow,
            CursorBlock entry,
            Clause first,
            Clause last,
            int failure
        )
        {
            if (first is not
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsPid } test, Patterns: [
                    Erlang.Pattern.Variable message, var guarded], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Variable sent } send, var body]
                    }
                }
                || last is not { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, var otherwise] }
                || ReadEventRecord(guarded) is not { Alias: { } state, Fields.Count: 1 } record
                || ReadEventRecord(otherwise) is not { Alias: { } other, Fields.Count: 0 } backup
                || !record.Tag.Equals(backup.Tag) || record.Count != backup.Count || !record.Fields.TryGetValue(to.Name, out int index)
                || !DistinctBindings(message, state) || message.Name == to.Name || sent.Name != message.Name
                || !IndependentVariables([ignored], other) || !MatchesVariables(test.Arguments, new Erlang.Pattern.Variable(to.Name))
                || !owner.ResolvesErlangBif(test) || ReadStateEventResult(body, state) is not { } yes
                || ReadStateEventResult(last.Body, other) is not { } no)
            {
                return false;
            }

            var end = new CursorBlock(() => EmitStateEventResult(no, 1, 0)) { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(1, index, 2);
                owner.Op(IsPid, LabelTag, end.Label);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 2);
                EmitMessageSource(send, location);
                EmitStateEventResult(yes, 0, 1);
            };
            flow.Place(entry);
            flow.Place(end);

            return true;
        }

        private bool PlanFieldEvent(CursorBlock entry, List<StateEvent> rows, int failure)
        {
            if (rows is not [
                {
                    Row.Guard: null, Record: { Fields.Count: 1 } record, Alias: null,
                    Pattern.Items: [_, Erlang.Pattern.Variable input], Row.Body: Expr.Tuple
                    {
                        Items: [_, Expr.RecordUpdate
                        {
                            Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable item, Expr.Variable previous] } call } computed]
                        }]
                    } body
                } row]
                || !DistinctBindings(input, row.State) || !record.Fields.TryGetValue(previous.Name, out int index)
                || input.Name == previous.Name || item.Name != input.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || PlanEventUpdate(row, body, computed) is not { } reply)
            {
                return false;
            }
            entry.Emit = () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(1, index, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCall(call, location);
                reply();
            };

            return true;
        }

        private bool PlanMatchedEvents(
            CursorFlow flow,
            CursorBlock entry,
            List<StateEvent> rows,
            CursorBlock miss,
            int failure
        )
        {
            if (rows is not [
                {
                    Alias: { } message, Record: { Fields.Count: 1 } record,
                    Pattern.Items: [_, Erlang.Pattern.Variable reference, Erlang.Pattern.Literal marker, var one, Erlang.Pattern.Variable reason],
                    Row.Guard: null, Row.Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal skip], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: var format }, Expr.Call write]
                                }
                            }]
                        },
                            var result]
                    }
                } first,
                {
                    Alias: null, Record: { Fields.Count: 1 } alternate,
                    Pattern.Items: [_, Erlang.Pattern.Variable other, Erlang.Pattern.Literal same, var two, var three],
                    Row.Guard: null, Row.Body: Expr.Tuple { Items: [Expr.Literal left, Expr.Literal right, Expr.Variable state] }
                } second]
                || !DistinctBindings(
                    first.State,
                    message,
                    reference,
                    reason,
                    data
                ) || !DistinctBindings(second.State, other)
                || !IsWildcard(one) || !IsWildcard(two) || !IsWildcard(three) || !IsWildcard(any) || !same.Value.Equals(marker.Value)
                || !record.Fields.TryGetValue(reference.Name, out int a) || !alternate.Fields.TryGetValue(other.Name, out int b)
                || !record.Tag.Equals(alternate.Tag) || record.Count != alternate.Count || second.State.Name != state.Name
                || selector.Name != reason.Name || !MatchesVariables(write.Arguments, data) || !TryResolveOrdinaryCallTarget(write, out _)
                || ReadColumnList(format, 1, 3) is not { Values: [Expr.RecordAccess x, Expr.RecordAccess y, Expr.Variable copied] } call
                || copied.Name != message.Name || !ReadsEventField(x, record, first.State) || !ReadsEventField(y, record, first.State)
                || PlanEventUpdate(first, result) is not { } reply)
            {
                return false;
            }

            var complete = new CursorBlock(reply) { Incoming = true };
            var next = new CursorBlock(() =>
            {
                owner.EmitTuplePart(1, b, 2);
                owner.Op(ExactEqualTest, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(left.Value);
                owner.LiteralOperand(right.Value);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            })
            { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitTuplePart(0, 2, 2);
                owner.Op(ExactEqualTest, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(marker.Value);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(1, a, 2);
                owner.EmitTuplePart(0, 1, 3);
                owner.Op(ExactEqualTest, LabelTag, next.Label);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(0, 4, 1);
                owner.Op(ExactNotEqualTest, LabelTag, complete.Label);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(skip.Value);
                EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
                owner.EmitTuplePart(
                    0,
                    x.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    y.Index,
                    2,
                    YRegisterTag
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
                owner.EmitConstant(call.Prefix[0], 0);
                var at = EmitBranchCall(call.Call, location);
                EmitBranchCall(write, at);
            };
            flow.Place(complete);
            flow.Place(next);

            return true;
        }

        private sealed record EventAction(
            Expr.Call Call,
            Term Left,
            Term Right,
            Term? Prefix
        );

        private EventAction? ReadEventAction(
            Expr body,
            StateEvent row,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable value
        )
        {
            if (body is not Expr.Call { Arguments: [Expr.Variable first, var data, Expr.Literal a, Expr.Literal b, Expr.Variable last] } call
                || first.Name != input.Name || last.Name != row.State.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            Term? prefix = null;
            if (data is Expr.List { Items: [Expr.Literal marker, var inner], Tail: null })
            {
                prefix = marker.Value;
                data = inner;
            }

            return data is Expr.Variable variable && variable.Name == value.Name ? new(
                call,
                a.Value,
                b.Value,
                prefix
            ) : null;
        }

        private bool PlanPayloadEvent(CursorBlock block, List<StateEvent> rows, CursorBlock miss)
        {
            if (rows is not [
                {
                    Record: null, Alias: null, Pattern.Items: [_, Erlang.Pattern.Variable source, var field],
                    Row.Body: Expr.Sequence { Items: [Expr.Call call, Expr.Call { Arguments: [] } after, var result] }
                } row]
                || !DistinctBindings(source, row.State) || !TryResolveOrdinaryCallTarget(after, out _)
                || ReadStateEventResult(result, row.State) is not { } key || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            Action project;
            if (field is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                && row.Row.Guard is null && DistinctBindings(
                    source,
                    row.State,
                    a,
                    b
                )
                && MatchesVariables(
                    call.Arguments,
                    a,
                    b,
                    source,
                    source,
                    row.State
                ))
            {
                project = () =>
                {
                    owner.EmitTupleCheck(4, 2, miss.Label);
                    EmitFrameAllocation(5, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(4, 0, 0);
                    owner.EmitTuplePart(4, 1, 1);
                    ReloadOutgoingY(0, 4);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                };
            }
            else if (field is Erlang.Pattern.Variable input && DistinctBindings(input, source, row.State)
                && row.Row.Guard is Expr.Call { Function: AutoImportNames.IsFunction } test
                && MatchesVariables(test.Arguments, input) && owner.ResolvesErlangBif(test)
                && ReadEventAction(
                    call,
                    row,
                    source,
                    input
                ) is { Prefix: null } action)
            {
                project = () =>
                {
                    owner.Op(IsFunction, LabelTag, miss.Label);
                    owner.Operand(XRegisterTag, 4);
                    EmitFrameAllocation(5, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitConstant(action.Left, 2);
                    owner.Op(Swap, XRegisterTag, 4);
                    owner.Operand(XRegisterTag, 1);
                    owner.MoveToX0(XRegisterTag, 3);
                    owner.EmitConstant(action.Right, 3);
                };
            }
            else
            {
                return false;
            }
            block.Emit = () =>
            {
                project();
                var at = EmitBranchCall(call, location);
                EmitBranchCall(after, at);
                EmitStateEventResult(key, 0, 1);
            };

            return true;
        }

        private sealed record ProjectedEvent(
            Expr.Call Format,
            EventAction Wrapped,
            Expr.RecordAccess? Access,
            EventAction? Plain,
            Expr.Call After,
            Term Result
        );

        private ProjectedEvent? ReadProjectedEvent(StateEvent row, Erlang.Pattern.Variable format)
        {
            if (row is not
                {
                    Record: null, Alias: null, Row.Guard: null, Pattern.Items: [
                    _, Erlang.Pattern.Variable input, _, Erlang.Pattern.Variable extra],
                    Row.Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call call },
                        var action, Expr.Call { Arguments: [] } after, var result]
                    }
                }
                || !DistinctBindings(
                    input,
                    format,
                    extra,
                    row.State,
                    value
                ) || !MatchesVariables(call.Arguments, format, extra)
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryResolveOrdinaryCallTarget(after, out _)
                || ReadStateEventResult(result, row.State) is not { } key)
            {
                return null;
            }

            if (action is Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.RecordAccess { Value: Expr.Variable variable } access },
                        Body: var selected
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var otherwise }]
                }
                && variable.Name == row.State.Name && ReadEventAction(
                    selected,
                    row,
                    input,
                    value
                ) is { Prefix: not null } yes
                && ReadEventAction(
                    otherwise,
                    row,
                    input,
                    value
                ) is { Prefix: null } no)
            {
                return new(
                    call,
                    yes,
                    access,
                    no,
                    after,
                    key
                );
            }

            return ReadEventAction(
                action,
                row,
                input,
                value
            ) is { Prefix: not null } single
                ? new(
                    call,
                    single,
                    null,
                    null,
                    after,
                    key
                ) : null;
        }

        private BeamSourceLocation EmitProjectedAction(EventAction action, bool trim, BeamSourceLocation previous)
        {
            if (action.Prefix is { } prefix)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 1);
                owner.EmitConstant(action.Right, 3);
                owner.EmitConstant(action.Left, 2);
            }
            else
            {
                owner.EmitConstant(action.Left, 2);
                owner.EmitConstant(action.Right, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(0, 0);
            if (trim)
            {
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.EmitSlotKills([0]);
            }

            return EmitBranchCall(action.Call, previous);
        }

        private BeamSourceLocation EmitEventFormat(Expr.Call format, bool projected)
        {
            EmitFrameAllocation(6, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            if (!projected)
            {
                owner.MoveToX0(XRegisterTag, 4);
            }

            return EmitBranchCall(format, location);
        }

        private bool PlanProjectedEvents(CursorFlow flow, CursorBlock entry, List<StateEvent> rows)
        {
            if (rows is not [
                { Pattern.Items: [_, _, Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Literal test, Erlang.Pattern.Variable item] }, _] } first,
                { Pattern.Items: [_, _, Erlang.Pattern.Variable field, _] } next]
                || ReadProjectedEvent(first, item) is not { Access: null } special
                || ReadProjectedEvent(next, field) is not { Access: { } access, Plain: { } simple } ordinary)
            {
                return false;
            }

            var done = new CursorBlock(() =>
            {
                EmitBranchCall(ordinary.After, location);
                EmitStateEventResult(ordinary.Result, 1, 2);
            })
            { Incoming = true };
            var plain = new CursorBlock(() => EmitProjectedAction(simple, false, CallLocation(ordinary.Format, location))) { Incoming = true };
            var fallback = new CursorBlock(() =>
            {
                var at = EmitEventFormat(ordinary.Format, false);
                owner.EmitRecordTest(
                    plain.Label,
                    YRegisterTag,
                    1,
                    Term.A(access.Name),
                    access.Arity
                );
                owner.EmitTuplePart(
                    1,
                    access.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitAtomTest(1, ErlangBooleanAtoms.False, plain.Label);
                EmitProjectedAction(ordinary.Wrapped, false, at);
                JumpTo(done.Label);
            })
            { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitNonemptyList(4, fallback.Label);
                owner.EmitListParts(
                    4,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, fallback.Label);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(test.Value);
                owner.EmitNonemptyList(2, fallback.Label);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitNilTest(XRegisterTag, 2, fallback.Label);
                var at = EmitEventFormat(special.Format, true);
                at = EmitProjectedAction(special.Wrapped, true, at);
                EmitBranchCall(special.After, at);
                EmitStateEventResult(special.Result, 0, 1);
            };
            flow.Place(fallback);
            flow.Place(plain);
            flow.Place(done);

            return true;
        }
    }
}
