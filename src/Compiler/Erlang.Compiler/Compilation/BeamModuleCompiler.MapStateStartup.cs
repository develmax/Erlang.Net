using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMapStateStartup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable source, MapPattern map], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Function: AutoImportNames.ProcessFlag, Arguments: [var option, var setting] } flag,
                        Expr.Call { Arguments: [Expr.Tuple { Items: [var key, Expr.Variable labelInput] }] } label,
                        Expr.Match { Pattern: Erlang.Pattern.Variable watch, Value: Expr.Call observe },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable store,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable callback, Expr.List { Items: [var config], Tail: Expr.Variable remaining }]
                            } create
                        },
                        .., Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, var product] }
                    ]
                    } sequence
                }] || ReadAtomMapFields(map) is not { Length: >= 2 } fields || fields.Length + 3 >= FirstReservedXRegister
                || !owner.ResolvesErlangBif(flag) || !TryFoldSourceConstant(option, out var name)
                || !TryFoldSourceConstant(setting, out var value) || !TryFoldSourceConstant(key, out var tag)
                || labelInput.Name != source.Name || !MatchesVariables(observe.Arguments, source)
                || !TryFoldSourceConstant(config, out var prefix) || remaining.Name != fields[^1].Variable.Name
                || !TryResolveOrdinaryCallTarget(label, out var labelModule)
                || !TryResolveOrdinaryCallTarget(observe, out var watchModule)
                || !TryResolveOrdinaryCallTarget(create, out var createModule)
                || !DistinctBindings([source, watch, store, .. fields.Select(field => field.Variable)]))
            {
                return false;
            }

            int count = fields.Length;
            var saved = fields.SkipLast(1).Select((field, index) => (field.Variable.Name, Slot: index + 1))
                .ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
            if (!saved.TryGetValue(callback.Name, out int cbSlot))
            {
                return false;
            }

            int frame = count + 2;
            saved.Add(store.Name, count);
            saved.Add(watch.Name, count + 1);
            if (sequence.Items.Count == 6 && sequence.Items[4] is Expr.Match { Pattern: Erlang.Pattern.Variable bound } match
                && product is Expr.Variable returned && bound.Name == returned.Name && !IsWildcard(bound)
                && !saved.ContainsKey(bound.Name) && bound.Name != source.Name && bound.Name != remaining.Name)
            {
                product = match.Value;
            }
            else if (sequence.Items.Count != 5)
            {
                return false;
            }

            product = product is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : product;
            if (product is not Expr.Tuple { Items: [Expr.Literal { Value: Atom record }, ..] } tuple)
            {
                return false;
            }

            var calls = new List<EntryCall>();
            var operands = new List<(int Tag, int Slot)>();
            foreach (var item in tuple.Items.Skip(1))
            {
                if (item is Expr.Variable field && saved.TryGetValue(field.Name, out int slot))
                {
                    operands.Add((YRegisterTag, slot));
                }
                else if (item is Expr.Call call && ReadEntryCall(call, []) is { } plan)
                {
                    operands.Add((calls.Count == 0 ? YRegisterTag : XRegisterTag, 0));
                    calls.Add(plan);
                }
                else
                {
                    return false;
                }
            }

            if (calls.Count != 2)
            {
                return false;
            }

            // The map is dead after this projection. Put the largest key in
            // its own register, and keep the tail intact until the nil test.
            int failure = owner.nextLabel - 2;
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
            EmitMapTest(3, failure);
            EmitKnownMapFields(
                XRegisterTag,
                3,
                failure,
                fields.Select((field, index) => (field.Key, XRegisterTag, index == count - 1 ? 3 : index + 4)).ToArray()
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(count + 3, frame);
            EmitFrameInitialization(0, 1);
            for (int index = 1; index < count; index++)
            {
                SaveOutgoingX(index + 3, index);
            }

            SaveOutgoingX(3, count);
            SaveOutgoingX(1, count + 1);
            owner.EmitConstant(value, 1);
            owner.EmitConstant(name, 0);
            var previous = EmitBranchCall(flag with { Module = ErlangModuleNames.Module }, location);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, count + 1);
            previous = EmitBranchCall(label with { Module = labelModule }, previous);
            ReloadOutgoingY(count + 1, 0);
            owner.EmitSlotKills([count + 1]);
            previous = EmitBranchCall(observe with { Module = watchModule }, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(YRegisterTag, count);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, count + 1);
            owner.EmitSlotKills([count]);
            ReloadOutgoingY(cbSlot, 0);
            previous = EmitBranchCall(create with { Module = createModule }, previous);
            SaveOutgoingX(0, count);
            for (int index = 0; index < calls.Count; index++)
            {
                var call = calls[index];
                if (index != 0)
                {
                    SaveOutgoingX(0, 0);
                }

                EmitEntryCallArguments(call);
                previous = EmitBranchCall(call.Call with { Module = call.Module }, previous);
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(record);
            foreach (var (operandTag, slot) in operands)
            {
                owner.Operand(operandTag, slot);
            }

            EmitTaggedValue(result, 0, 0);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
