using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedOption(
            Expr.Call Projection,
            Expr.Call Create,
            Term Parameter,
            Term Key,
            Term[] Prefix
        );

        private MappedOption? ReadMappedOption(Expr expression, string ownerName, string data)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Variable parent, var id, Expr.List
                    {
                        Items: [.., Expr.Tuple { Items: [var key, Expr.Call { Arguments: [Expr.Variable source] } query] }],
                        Tail: null
                    } options]
                } create || ownerName != parent.Name || source.Name != data
                || !TryFoldSourceConstant(id, out var parameter) || !TryFoldSourceConstant(key, out var tag)
                || !TryResolveOrdinaryCallTarget(query, out var module) || !TryResolveOrdinaryCallTarget(create, out var target))
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var part in options.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(part, out var literal))
                {
                    return null;
                }
                prefix.Add(literal);
            }

            return new(
                query with { Module = module },
                create with { Module = target },
                parameter,
                tag,
                prefix.ToArray()
            );
        }

        private BeamSourceLocation EmitMappedOption(
            MappedOption option,
            BeamSourceLocation previous,
            int data,
            int parent,
            int? projected = null
        )
        {
            ReloadOutgoingY(data, 0);
            var at = EmitBranchCall(option.Projection, previous);
            EmitOwnedRecordHeap(3 + (option.Prefix.Length + 1) * ConsHeapWords, 1);
            EmitWrappingOption(option.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, option.Prefix.Length == 0 ? 2 : 0);
            for (int i = option.Prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(option.Prefix[i]), 0, i == 0 ? 2 : 0);
            }
            if (projected.HasValue)
            {
                EmitSavedRecordField(parent, projected.Value, 0);
                owner.EmitConstant(option.Parameter, 1);
            }
            else
            {
                owner.EmitConstant(option.Parameter, 1);
                ReloadOutgoingY(parent, 0);
            }

            return EmitBranchCall(option.Create, at);

            void EmitWrappingOption(Term tag)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }
        }

        private sealed record SavedConstructorEffect(
            Expr.Call Target,
            List<(int Destination, int Slot)> Sources,
            List<(int Destination, Term Constant)> Constants
        );

        private SavedConstructorEffect? ReadSavedConstructorEffect(
            Expr expression,
            Dictionary<string, int> bindings,
            Dictionary<string, Term>? constants = null,
            string? fresh = null
        )
        {
            if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }
            var effect = new SavedConstructorEffect(call with { Module = module }, [], []);
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                var operand = call.Arguments[i];
                if (operand is Expr.Variable variable && bindings.TryGetValue(variable.Name, out int position))
                {
                    if (i != 0 || variable.Name != fresh)
                    {
                        effect.Sources.Add((i, position));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(operand, out var literal, constants))
                {
                    effect.Constants.Add((i, literal));
                }
                else
                {
                    return null;
                }
            }

            return effect;
        }

        private BeamSourceLocation EmitSavedConstructorEffect(SavedConstructorEffect effect, BeamSourceLocation previous)
        {
            owner.EmitOrderedTailMoves([], effect.Constants, effect.Sources);

            return EmitBranchCall(effect.Target, previous);
        }

        private static Atom? ReadNullaryReceiver(Expr.Call invoke, string name) =>
            invoke is
            {
                DynamicRemote: true, Arguments: [
                    Expr.Variable module, Expr.Literal { Value: Atom method }, Expr.List { Items.Count: 0, Tail: null }
                ]
            } && module.Name == name ? method : null;

        private bool TryEmitMappedFieldReplacement(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call { Arguments: [Expr.Variable source, _, _] } read },
                            Expr.Call { Arguments: [Expr.Variable previous] } disconnect,
                            Expr.Call { Arguments: [Expr.Variable old] } release,
                            Expr.Match { Pattern: Erlang.Pattern.Variable item, Value: Expr.Call { Arguments: [Expr.Variable root, _, _] } create },
                            ..,
                            Expr.Call { Arguments: [Expr.Variable container, Expr.Variable child, var options] } connect,
                            Expr.Call { Arguments: [Expr.Variable saved] } refresh,
                            Expr.RecordUpdate update
                        ]
                    } steps
                }
            ] || ReadEventRecord(pattern) is not { } state || !CheckEventDefinitions(state, data, item)
                || !state.Fields.TryGetValue(source.Name, out int selector)
                || !state.Fields.TryGetValue(previous.Name, out int released) || previous.Name != old.Name
                || !state.Fields.TryGetValue(root.Name, out int parent)
                || !state.Fields.TryGetValue(container.Name, out int layout) || container.Name != saved.Name
                || item.Name != child.Name || !TryFoldSourceConstant(options, out var config)
                || ReadNullaryReceiver(read, source.Name) is not { } method
                || ReadMappedOption(create, root.Name, data.Name) is not { } option
                || !TryResolveOrdinaryCallTarget(disconnect, out var before)
                || !TryResolveOrdinaryCallTarget(release, out var remove)
                || !TryResolveOrdinaryCallTarget(connect, out var add)
                || !TryResolveOrdinaryCallTarget(refresh, out var final)
                || ReadPairedEventUpdate(
                    update,
                    state,
                    item.Name,
                    data.Name
                ) is not { } changes)
            {
                return false;
            }

            var effects = new List<SavedConstructorEffect>();
            var bindings = new Dictionary<string, int> { [item.Name] = 2, [data.Name] = 1 };
            foreach (var action in steps.Items.Skip(4).SkipLast(3))
            {
                if (ReadSavedConstructorEffect(action, bindings, fresh: effects.Count == 0 ? item.Name : null) is not { } effect)
                {
                    return false;
                }
                effects.Add(effect);
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                state.Tag,
                state.Count
            );
            EmitBranchFrame(1, 3);
            owner.EmitTuplePart(0, selector, 0);
            owner.EmitConstant(method, 1);
            owner.EmitCallLine(read, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            owner.Op(GetTupleElement, YRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, released);
            owner.Operand(YRegisterTag, 2);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(disconnect with { Module = before }, CallLocation(read, location));
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2]);
            at = EmitBranchCall(release with { Module = remove }, at);
            at = EmitMappedOption(
                option,
                at,
                1,
                3,
                parent
            );
            SaveOutgoingX(0, 2);
            foreach (var action in effects)
            {
                at = EmitSavedConstructorEffect(action, at);
            }
            owner.Op(GetTupleElement, YRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, layout);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(config, 2);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(connect with { Module = add }, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 3);
            EmitBranchCall(refresh with { Module = final }, at);
            EmitOwnedRecordHeap(state.Count + 1, 0);
            EmitOwnedRecordUpdate(
                state.Count,
                YRegisterTag,
                2,
                0,
                changes
            );
            owner.EmitFrameReturn(3);

            return true;
        }

        private bool TryEmitMappedInitializer(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ownerInput, Erlang.Pattern.Variable module], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable replacement, Value: Expr.Call invoke },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable retained, Erlang.Pattern.Variable objectState] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.List { Tail: null, Items: [Expr.Variable parent, Expr.Variable values] }]
                            } recurse
                        },
                            Expr.Tuple
                        {
                            Items: [
                                    Expr.Variable left,
                                    Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [{ Value: Expr.Variable callback }] } update
                                ]
                        }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable data], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable root, Value: Expr.Call { Arguments: [Expr.Variable initial] } start
                        }, ..,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var constructed] } load
                        },
                            Expr.Tuple { Items: [Expr.Variable first, Expr.Variable last] }
                        ]
                    } steps
                }
            ] || !DistinctBindings(
                ownerInput,
                module,
                replacement,
                retained,
                objectState
            )
                || !DistinctBindings(
                    input,
                    data,
                    root,
                    result
                ) || !IsDirectStateBif(guard, AutoImportNames.IsAtom, module.Name)
                || ReadNullaryReceiver(invoke, module.Name) is not { } method
                || recurse.Function != function.Name || parent.Name != ownerInput.Name || values.Name != replacement.Name
                || left.Name != retained.Name || basis.Name != objectState.Name || callback.Name != module.Name
                || update.Arity >= RecordUpdateArityLimit || update.Fields[0].Index < 1 || update.Fields[0].Index >= update.Arity
                || initial.Name != input.Name || first.Name != root.Name || last.Name != result.Name
                || !TryResolveOrdinaryCallTarget(start, out var origin) || !HasOrdinaryClosedTryTarget(load)
                || !HasProvenRecordInput(
                    localFunctions[(load.Function, 1)],
                    -1,
                    update.Name,
                    update.Arity
                )
                || ReadProjectionFields(constructed) is not { } fields || fields.Count != update.Arity)
            {
                return false;
            }

            // The only non-recursive return contains a proven record. A
            // recursive return can only replace one field on that record.
            var bound = new HashSet<string>([input.Name, data.Name, root.Name, result.Name]);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var commands = new List<(string? Output, Expr Value)>();
            int width = 2;
            foreach (var step in steps.Items.Skip(1).SkipLast(2))
            {
                if (step is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var rhs })
                {
                    if (IsWildcard(name) || !bound.Add(name.Name))
                    {
                        return false;
                    }
                    var resolved = SubstituteConstants(rhs, constants);
                    if (TryFoldSourceConstant(resolved, out var literal))
                    {
                        constants.Add(name.Name, literal);
                        continue;
                    }
                    width++;
                    commands.Add((name.Name, resolved));
                }
                else
                {
                    commands.Add((null, SubstituteConstants(step, constants)));
                }
            }

            var slots = new Dictionary<string, int> { [data.Name] = width - 1, [root.Name] = width - 2 };
            var planned = new List<(int Slot, MappedOption? Option, SavedConstructorEffect? Effect)>();
            string? fresh = root.Name;
            bool found = false;
            foreach (var (output, value) in commands)
            {
                int slot = output is null ? -1 : width - slots.Count - 1;
                if (output is not null && ReadMappedOption(value, root.Name, data.Name) is { } mapped)
                {
                    planned.Add((slot, mapped, null));
                    found = true;
                }
                else if (ReadSavedConstructorEffect(value, slots, fresh: fresh) is { } action)
                {
                    planned.Add((slot, null, action));
                }
                else
                {
                    return false;
                }
                if (output is not null)
                {
                    slots.Add(output, slot);
                }
                fresh = output;
            }
            if (!found)
            {
                return false;
            }

            var operands = new List<(int Slot, Term? Literal)>();
            foreach (var field in fields)
            {
                if (field is Expr.Variable variable && slots.TryGetValue(variable.Name, out int slot))
                {
                    operands.Add((slot, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(field, out var literal, constants))
                {
                    operands.Add((-1, literal));
                }
                else
                {
                    return false;
                }
            }

            int initialize = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            owner.Op(IsAtom, LabelTag, initialize);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(method, 1);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(recurse, CallLocation(invoke, location));
            EmitOwnedRecordHeap(update.Arity + 1 + 3, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                1,
                1,
                [(update.Fields[0].Index, YRegisterTag, 0, null)],
                operandType: AtomTypeBits
            );
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);

            Mark(initialize);
            EmitFrameAllocation(4, width);
            EmitFrameInitialization(0, width - 1);
            SaveOutgoingX(3, width - 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(start with { Module = origin }, location);
            SaveOutgoingX(0, width - 2);
            foreach (var command in planned)
            {
                at = command.Option is { } option
                    ? EmitMappedOption(
                        option,
                        at,
                        width - 1,
                        width - 2
                    )
                    : EmitSavedConstructorEffect(command.Effect!, at);
                if (command.Slot >= 0)
                {
                    SaveOutgoingX(0, command.Slot);
                }
            }
            EmitOwnedRecordHeap(fields.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var (slot, literal) in operands)
            {
                if (literal is not null)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }
            owner.MoveRegister(
                YRegisterTag,
                width - 2,
                YRegisterTag,
                width - 1
            );
            EmitRangeTrim(width - 1, 1);
            EmitBranchCall(load, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
