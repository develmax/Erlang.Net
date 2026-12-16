using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKeyedResourcePair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable id, Erlang.Pattern.Variable collection],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable resource,
                            Value: Expr.Call
                            {
                                Arguments: [
                                        var mode, Expr.Variable parent,
                                        Expr.List { Tail: null, Items: [Expr.Tuple { Items: [var key, Expr.Variable title] }] }
                                    ]
                            } create
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple tuple,
                            Value: Expr.Call { Arguments: [Expr.Variable name, var position, Expr.Variable table] } lookup
                        } match,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable child,
                            Value: Expr.Call
                            {
                                DynamicRemote: true, Arguments: [
                                        Expr.Variable remote, Expr.Literal { Value: Atom method },
                                        Expr.List { Tail: null, Items: [Expr.Variable baseValue, Expr.Variable extra] }
                                    ]
                            } launch
                        },
                            Expr.Call { Arguments: [Expr.Variable destination, Expr.Variable item, var settings] } connect,
                            Expr.Call { Arguments: [Expr.Variable own, Expr.Variable saved, var options] } finish,
                            Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                        ]
                    }
                }
            ] || !IndependentVariables(
                tuple.Items,
                context,
                id,
                collection,
                resource,
                child
            )
                || !DistinctBindings(
                    context,
                    id,
                    collection,
                    resource,
                    child
                )
                || parent.Name != context.Name || title.Name != id.Name || name.Name != id.Name
                || table.Name != collection.Name || baseValue.Name != context.Name || destination.Name != resource.Name
                || item.Name != child.Name || own.Name != context.Name || saved.Name != resource.Name
                || left.Name != child.Name || right.Name != resource.Name
                || !TryFoldSourceConstant(mode, out var selector) || !TryFoldSourceConstant(key, out var label)
                || !TryFoldSourceConstant(position, out var index) || !TryFoldSourceConstant(settings, out var first)
                || !TryFoldSourceConstant(options, out var second)
                || !TryResolveOrdinaryCallTarget(create, out var constructor)
                || !TryResolveOrdinaryCallTarget(lookup, out var source)
                || !TryResolveOrdinaryCallTarget(connect, out var target)
                || !TryResolveOrdinaryCallTarget(finish, out var final))
            {
                return false;
            }
            var projections = tuple.Items.Select((p, n) => (Field: (Erlang.Pattern.Variable)p, Index: n))
                .Where(p => !IsWildcard(p.Field)).ToArray();
            if (projections is not [var module, var value] || module.Field.Name != remote.Name || value.Field.Name != extra.Name)
            {
                return false;
            }

            int miss = Label();
            EmitFrameAllocation(3, 3, 3 + ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(selector, 0);
            var at = EmitBranchCall(create with { Module = constructor }, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(index, 1);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(lookup with { Module = source }, at);
            if (ReturnsLookupResult(source, lookup.Function, lookup.Arguments.Count))
            {
                owner.Op(IsTuple, LabelTag, miss);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.Op(TestArity, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            }
            else
            {
                EmitTupleArityGuard(0, tuple.Items.Count, miss);
            }
            owner.EmitTuplePart(0, module.Index, 1);
            owner.EmitTuplePart(0, value.Index, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(method, 3);
            ReloadOutgoingY(2, 0);
            owner.EmitCallLine(launch, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(first, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(connect with { Module = target }, CallLocation(launch, at));
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(second, 2);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            EmitBranchCall(finish with { Module = final }, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(2);
            EmitBinaryDetailBadMatch(miss, match, lookup);

            return true;
        }

        private static bool CheckEventDefinitions(EventRecord state, params Erlang.Pattern.Variable[] names) =>
            state.Alias is { } basis && DistinctBindings([basis, .. names])
            && !names.Any(name => state.Fields.ContainsKey(name.Name));

        private static (int Index, int Tag, int Source, Term? Literal)[]? ReadPairedEventUpdate(
            Expr.RecordUpdate update,
            EventRecord state,
            string first,
            string second
        )
        {
            if (update is not { Value: Expr.Variable basis, Fields.Count: 2 }
                || basis.Name != state.Alias?.Name || update.Arity != state.Count || update.Name != state.Tag.Name
                || update.Arity >= RecordUpdateArityLimit || update.Fields[0].Index == update.Fields[1].Index)
            {
                return null;
            }
            var fields = new Dictionary<string, int>();
            foreach (var field in update.Fields)
            {
                if (field.Index < 1 || field.Index >= state.Count || field.Value is not Expr.Variable value
                    || !fields.TryAdd(value.Name, field.Index))
                {
                    return null;
                }
            }
            if (first == second || !fields.TryGetValue(first, out int a) || !fields.TryGetValue(second, out int b))
            {
                return null;
            }

            return a < b ? [(a, YRegisterTag, 1, null), (b, YRegisterTag, 0, null)]
                : [(b, YRegisterTag, 0, null), (a, YRegisterTag, 1, null)];
        }

        private bool TryEmitConditionalResourcePair(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable flag,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Less or ErlangOperators.Greater or ErlangOperators.LessOrEqual
                                        or ErlangOperators.GreaterOrEqual,
                                Left: Expr.List { Tail: null, Items: [Expr.Call left, Expr.Call right] },
                                Right: var bound
                            } test
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Variable enabled,
                            Right: Expr.Call { Arguments: [Expr.Variable context] } begin
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable id, Value: Expr.Call { Arguments: [Expr.Variable provider] } query
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                            Value: Expr.Call { Arguments: [Expr.Variable outer, Expr.Variable key, Expr.Variable options] } load
                        },
                            Expr.Call { Arguments: [Expr.Variable container] } refresh,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Variable finish,
                            Right: Expr.Call { Arguments: [Expr.Variable release] } end
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Call { Arguments: [Expr.Variable resource] } resolve,
                            Right: var eventValue
                        },
                            Expr.RecordUpdate update
                        ]
                    }
                }
            ] || ReadEventRecord(pattern) is not { } record || !CheckEventDefinitions(
                record,
                flag,
                id,
                first,
                second
            )
                || flag.Name != enabled.Name || finish.Name != enabled.Name || release.Name != context.Name
                || outer.Name != context.Name || key.Name != id.Name || resource.Name != first.Name
                || !record.Fields.TryGetValue(context.Name, out int objectField)
                || !record.Fields.TryGetValue(provider.Name, out int sourceField)
                || !record.Fields.TryGetValue(options.Name, out int listField)
                || !record.Fields.TryGetValue(container.Name, out int layoutField)
                || ReadPairedEventUpdate(
                    update,
                    record,
                    first.Name,
                    second.Name
                ) is not { } changes
                || ReadEntryCall(left, []) is not { } initial || ReadEntryCall(right, []) is not { } next
                || !TryFoldSourceConstant(bound, out var limit) || !TryFoldSourceConstant(eventValue, out var message)
                || !TryResolveOrdinaryCallTarget(begin, out var openModule)
                || !TryResolveOrdinaryCallTarget(query, out var searchModule)
                || !TryResolveOrdinaryCallTarget(load, out var loadModule)
                || !TryResolveOrdinaryCallTarget(refresh, out var refreshModule)
                || !TryResolveOrdinaryCallTarget(end, out var closeModule)
                || !TryResolveOrdinaryCallTarget(resolve, out var resolveModule) || !HasFixedTupleCallResult(load, 2))
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                0,
                record.Tag.Name,
                record.Count
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    record.Tag,
                    record.Count
                );
            }
            int skip = Label();
            int done = Label();
            EmitBranchFrame(1, 4);
            EmitEntryCall(initial);
            SaveOutgoingX(0, 3);
            var at = CallLocation(left, location);
            EmitEntryCall(next, at);
            at = CallLocation(right, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.Op(GetTupleElement, YRegisterTag, 4);
            owner.Operand(BeamWire.UnsignedTag, objectField);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, test.Operator, 2));
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.LiteralOperand(limit);
            owner.Operand(YRegisterTag, 3);
            TestFlag(skip);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(begin with { Module = openModule }, at);
            Mark(skip);
            EmitSavedRecordField(4, sourceField, 0);
            at = EmitBranchCall(query with { Module = searchModule }, at);
            EmitSavedRecordField(4, listField, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(load with { Module = loadModule }, at);
            EmitRangeProjection(0, 1, 1);
            EmitSavedRecordField(4, layoutField, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(refresh with { Module = refreshModule }, at);
            TestFlag(done);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2, 3]);
            EmitBranchCall(end with { Module = closeModule }, at);
            Mark(done);
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 3);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(resolve with { Module = resolveModule }, at);
            owner.EmitConstant(message, 1);
            owner.instructions.WriteByte(Send);
            EmitOwnedRecordHeap(record.Count + 1, 0);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                2,
                0,
                changes
            );
            owner.EmitFrameReturn(3);

            return true;

            void TestFlag(int miss)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(YRegisterTag, 3);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            }
        }
    }
}
