using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedFieldList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    { Items: [Pattern.Tuple { Items: [Pattern.Tuple left, Pattern.Tuple right] }, Pattern.Variable suffix] }, ..]
                } row]
                || left.Items.Count < 2 || right.Items.Count < 2 || function.Arity is not (1 or 3))
            {
                return false;
            }

            // Two aggregates supply a sequence of unary consumers. One
            // projection can wait until the final list construction.
            var fields = left.Items.Concat(right.Items).Append(suffix).ToArray();
            var parameters = fields.Concat(row.Patterns.Skip(1)).ToArray();
            if (!parameters.All(p => p is Pattern.Variable) || !DistinctBindings(parameters.Cast<Pattern.Variable>().ToArray()))
            {
                return false;
            }

            Expr result = row.Body;
            Expr.Call? convert = null;
            Expr.Call? prepare = null;
            Pattern.Variable? prefix = null;
            if (function.Arity == 3)
            {
                if (row.Patterns is not [_, Pattern.Variable arg, Pattern.Variable rest]
                    || row.Body is not Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable binding,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Call { Arguments: [Expr.Variable value] } start, Right: Expr.Variable tail
                                }]
                            } join
                        }, var end]
                    }
                    || value.Name != arg.Name || tail.Name != rest.Name
                    || !DistinctBindings(parameters.Cast<Pattern.Variable>().Append(binding).ToArray())
                    || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(join, out _))
                {
                    return false;
                }

                result = end;
                prefix = binding;
                convert = start;
                prepare = join;
            }

            if (result is not Expr.Call { Arguments: [var literal, Expr.List { Tail: null } list] } finish
                || !TryFoldSourceConstant(literal, out var key) || !TryResolveOrdinaryCallTarget(finish, out _)
                || list.Items.Count != fields.Length + (prefix is null ? 0 : 1)
                || prefix is not null && (list.Items[0] is not Expr.Variable leading || leading.Name != prefix.Name))
            {
                return false;
            }

            int frame = list.Items.Count - 1;
            int firstSlot = fields.Length - 4;
            int secondSlot = firstSlot + 1;
            int suffixSlot = secondSlot + 1;
            var sites = new List<(Expr.Call Call, int Slot, int Index, int Result)>();
            var sources = new List<(int Tag, int Register)>();
            if (prefix is not null)
            {
                sources.Add((YRegisterTag, frame - 1));
            }
            var seen = new HashSet<int>();
            int deferred = -1;
            foreach (var item in list.Items.Skip(sources.Count))
            {
                var call = item as Expr.Call;
                Expr? operand = call is { Arguments: [var argument] } ? argument : item;
                if (operand is not Expr.Variable variable)
                {
                    return false;
                }

                int index = Array.FindIndex(fields, field => ((Pattern.Variable)field).Name == variable.Name);
                if (index < 0 || !seen.Add(index))
                {
                    return false;
                }

                if (call is null)
                {
                    if (index >= left.Items.Count || deferred >= 0)
                    {
                        return false;
                    }

                    deferred = index;
                    sources.Add((XRegisterTag, 1));
                    continue;
                }

                if (!HasOrdinaryClosedTryTarget(call))
                {
                    return false;
                }

                bool last = index == fields.Length - 1;
                bool first = index < left.Items.Count;
                if (last != (sources.Count == frame) || !last && first != (sites.Count < left.Items.Count - 1))
                {
                    return false;
                }

                // Reuse the second tuple immediately after its last read,
                // then exchange the last result with the saved suffix.
                int slot = sites.Count < firstSlot ? firstSlot - sites.Count - 1
                    : sites.Count == firstSlot ? secondSlot : suffixSlot;
                sites.Add((call, first ? firstSlot : secondSlot, first ? index : index - left.Items.Count, slot));
                sources.Add(last ? (XRegisterTag, 0) : (YRegisterTag, slot));
            }
            if (deferred < 0 || sites.Count != fields.Length - 1)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int pair = function.Arity;
            int outer = pair + 1;
            int aggregate = outer + 1;
            if (!HasOnlyLocalCalls(function, function.Arity, (_, site) => ReturnsTuple(
                site.Arguments[0],
                2,
                new(),
                exact: true
            )))
            {
                EmitTupleArityGuard(0, 2, failure);
            }
            owner.EmitTuplePart(0, 0, pair);
            // The suffix belongs to the success frame. Do not let late
            // sibling scheduling separate the two incoming projections.
            owner.frameEntryTupleReads.Add((failure + 1, 0, 1, outer));
            owner.EmitTuplePart(0, 1, outer);
            EmitTupleArityGuard(pair, 2, failure);
            owner.EmitTuplePart(pair, 0, aggregate);
            EmitTupleArityGuard(aggregate, left.Items.Count, failure);
            owner.EmitTuplePart(pair, 1, pair);
            EmitTupleArityGuard(pair, right.Items.Count, failure);
            EmitFrameAllocation(aggregate + 1, frame);
            EmitFrameInitialization(0, firstSlot);
            SaveOutgoingX(aggregate, firstSlot);
            SaveOutgoingX(pair, secondSlot);
            SaveOutgoingX(outer, suffixSlot);
            var at = location;
            if (convert is not null && prepare is not null)
            {
                SaveOutgoingX(2, frame - 1);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(convert, at);
                ReloadOutgoingY(frame - 1, 1);
                EmitFrameInitialization(frame - 1, frame);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                at = EmitBranchCall(prepare, at);
            }

            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if (i == sites.Count - 1)
                {
                    owner.Op(Swap, YRegisterTag, suffixSlot);
                    owner.Operand(XRegisterTag, 0);
                }
                else if (i == 0 && prefix is null)
                {
                    owner.EmitTuplePart(aggregate, site.Index, 0);
                }
                else
                {
                    EmitSavedTuplePart(
                        site.Slot,
                        site.Index,
                        XRegisterTag,
                        1
                    );
                    SaveOutgoingX(0, i == 0 ? frame - 1 : sites[i - 1].Result);
                    owner.MoveToX0(XRegisterTag, 1);
                }
                at = EmitBranchCall(site.Call, at);
            }

            EmitOwnedRecordHeap(2 * sources.Count, 1);
            EmitSavedTuplePart(
                firstSlot,
                deferred,
                XRegisterTag,
                1
            );
            EmitFormattingSingleton(XRegisterTag, 0);
            for (int i = sources.Count - 2; i >= 0; i--)
            {
                owner.Op(PutList, sources[i].Tag, sources[i].Register);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, i == 0 ? 1 : 0);
            }
            owner.EmitConstant(key, 0);
            EmitBranchTail(finish, frame, at);

            return true;
        }

        private bool TryEmitTupleFieldEffectReturn(FunctionDefinition function)
        {
            if (TryEmitProjectedFieldList(function))
            {
                return true;
            }

            if (owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [var action, var result]
                    }
                } clause
                ]
                || DiscardedCall(action) is not { Arguments: [Expr.Variable used] } call
                || !TryResolveOrdinaryCallTarget(call, out string? module)
                || !AttributeLiteral.TryNormalizeConstant(result, out Term constant))
            {
                return false;
            }

            int input = -1;
            Pattern.Tuple? tuple = null;
            var bindings = new List<Pattern.Variable>();
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Tuple shape && tuple is null
                    && shape.Items.All(field => field is Pattern.Variable))
                {
                    input = index;
                    tuple = shape;
                    bindings.AddRange(shape.Items.Cast<Pattern.Variable>());
                }
                else if (clause.Patterns[index] is Pattern.Variable parameter)
                {
                    bindings.Add(parameter);
                }
                else
                {
                    return false;
                }
            }

            if (tuple is null || !DistinctBindings(bindings.Where(binding => binding.Name != VariableScopeNames.Wildcard).ToArray())
                || Array.FindIndex(
                    tuple.Items.ToArray(),
                    field => field is Pattern.Variable variable
                    && variable.Name == used.Name && variable.Name != VariableScopeNames.Wildcard
                ) is not (>= 0 and var field))
            {
                return false;
            }

            // The checked tuple is the only input needed by the effect. Its named
            // fields need a register only when the call reads them.
            owner.EmitTupleCheck(input, tuple.Items.Count, owner.nextLabel - 2);
            EmitFrameAllocation(input + 1, 0);
            owner.EmitTuplePart(input, field, 0);
            owner.EmitCallLine(call, location);
            Call(module, call.Function, 1);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private static Expr.Call? DiscardedCall(Expr expression) => expression switch
        {
            Expr.Call call => call,
            Expr.Match { Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard }, Value: Expr.Call call } => call,
            _ => null
        };

        private bool TryEmitNodeGuardPreservedTupleEffect(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Tuple guardTuple, Pattern.Variable state],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Call { Function: AutoImportNames.Node, Arguments: [Expr.Variable tested] } remoteNode,
                        Right: Expr.Call { Function: AutoImportNames.Node, Arguments: [] } localNode
                    },
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                },
                {
                    Patterns: [Pattern.Variable input, Pattern.Tuple stateTuple],
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                var action,
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom effectTag }, Expr.Tuple rebuilt] }
                            ]
                    }
                },
                {
                    Patterns: [Pattern.Variable ignored, Pattern.Variable fallbackState],
                    Guard: null,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom fallbackTag }, Expr.Variable fallbackReturn] }
                }
                ]
                || state.Name != returned.Name || fallbackState.Name != fallbackReturn.Name
                || !DistinctBindings(state) || !DistinctBindings(fallbackState) || ignored.Name == fallbackState.Name
                || !tag.Equals(effectTag) || !tag.Equals(fallbackTag)
                || ReadFields(guardTuple, state) is not { } guardFields
                || ReadFields(stateTuple, input) is not { } stateFields
                || Array.IndexOf(guardFields, tested.Name) is not (>= 0 and var endpoint)
                || !owner.ResolvesErlangBif(remoteNode) || !owner.ResolvesErlangBif(localNode)
                || !ReturnsMatchedValue(stateTuple, rebuilt)
                || DiscardedCall(action) is not { Arguments: [Expr.Variable first, Expr.Variable second, Expr.Call prepare] } effect
                || prepare.Arguments is not [Expr.Variable eventValue] || input.Name != eventValue.Name
                || Array.IndexOf(stateFields, first.Name) is not (>= 0 and var firstField)
                || Array.IndexOf(stateFields, second.Name) is not (>= 0 and var secondField)
                || firstField >= secondField
                || !TryResolveOrdinaryCallTarget(prepare, out string? prepareModule)
                || !TryResolveOrdinaryCallTarget(effect, out string? effectModule))
            {
                return false;
            }

            int guardedFailure = Label();
            int unchanged = Label();
            owner.EmitTupleCheck(0, guardFields.Length, guardedFailure);
            owner.EmitTuplePart(0, endpoint, 2);
            owner.Op(BifOne, LabelTag, guardedFailure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 1));
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(2, AtomTypeBits);
            owner.EmitTypedRegister(3, AtomTypeBits);

            Mark(guardedFailure);
            owner.EmitTupleCheck(1, stateFields.Length, unchanged);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitCallLine(prepare, location);
            Call(prepareModule, prepare.Function, 1);
            EmitSavedTuplePart(
                0,
                firstField,
                XRegisterTag,
                1
            );
            EmitSavedTuplePart(
                0,
                secondField,
                XRegisterTag,
                2
            );
            owner.EmitOrderedTailMoves([(0, 1), (1, 2), (2, 0)], []);
            owner.EmitCallLine(effect, CallLocation(prepare, location));
            Call(effectModule, effect.Function, 3);
            EmitStateResult(
                tag,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);

            Mark(unchanged);
            EmitStateResult(
                tag,
                XRegisterTag,
                1,
                2
            );
            owner.instructions.WriteByte(Return);

            return true;

            static string[]? ReadFields(Pattern.Tuple tuple, Pattern.Variable parameter)
            {
                if (!DistinctBindings(parameter) || !tuple.Items.All(field => field is Pattern.Variable)
                    || !DistinctBindings(tuple.Items.Cast<Pattern.Variable>().Append(parameter)
                        .Where(binding => binding.Name != VariableScopeNames.Wildcard).ToArray()))
                {
                    return null;
                }

                return tuple.Items.Cast<Pattern.Variable>().Select(field => field.Name).ToArray();
            }
        }

        private void EmitSavedTuplePart(
            int slot,
            int field,
            int destinationTag,
            int destination
        )
        {
            owner.Op(GetTupleElement, YRegisterTag, slot);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(destinationTag, destination);
        }
    }
}
