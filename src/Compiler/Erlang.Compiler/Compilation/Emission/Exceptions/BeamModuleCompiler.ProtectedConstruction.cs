using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedConstructionStage(Expr.Call Call, LinearOperand[] Operands, LinearBinding Output);

        // Keep protected and unprotected calls in source order. A value
        // needed on a cleanup edge stays live throughout the protected region.
        private bool TryEmitProtectedConstruction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [_, .., Expr.Try
                            {
                                Clauses: [], After: null,
                                Body: Expr.Sequence { Items: [_, .., Expr.Tuple { Items: [Expr.Variable returned, var record] }] } body,
                                Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Variable kind, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable trace]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call
                                        {
                                            Arguments: [var template,
                                Expr.List { Tail: null } args]
                                        } report, _, ..,
                                Expr.Call
                                        {
                                            Module: ErlangModuleNames.Module, DynamicRemote: false,
                                            Function: ErlangRaiseBifNames.Raise
                                        } raise]
                                    } cleanup
                                }]
                            }]
                        } sequence
                    }]
                || !DistinctBindings(
                    input,
                    kind,
                    reason,
                    trace
                ) || !MatchesVariables(args.Items, reason, trace)
                || !TryFoldSourceConstant(template, out var message) || !TryResolveOrdinaryCallTarget(report, out _)
                || !MatchesVariables(
                    raise.Arguments,
                    kind,
                    reason,
                    trace
                )
                || (record is Expr.RecordConstruction { Wildcard: null } construct ? RecordExpressions.Create(construct) : record)
                    is not Expr.Tuple state)
                return false;

            var stages = new List<ProtectedConstructionStage>();
            var initial = new LinearBinding(0);
            var variablesByName = new Dictionary<string, LinearBinding>(StringComparer.Ordinal) { [input.Name] = initial };
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (expression is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call make }
                    || IsWildcard(name) || Visit(make) is not { } value || !variablesByName.TryAdd(name.Name, value))
                    return false;
            }

            if (variablesByName.ContainsKey(kind.Name) || variablesByName.ContainsKey(reason.Name)
                || variablesByName.ContainsKey(trace.Name))
                return false;

            var release = new List<(Expr.Call Call, LinearBinding Input)>();
            foreach (var expression in cleanup.Items.Skip(1).SkipLast(1))
            {
                if (expression is not Expr.Call { Arguments: [Expr.Variable source] } close || !TryResolveOrdinaryCallTarget(close, out _)
                    || !variablesByName.TryGetValue(source.Name, out var value))
                    return false;

                release.Add((close, value));
            }

            int entry = stages.Count;
            foreach (var expression in body.Items.SkipLast(1))
            {
                if (expression is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call make })
                {
                    if (IsWildcard(name) || Visit(make) is not { } value || !variablesByName.TryAdd(name.Name, value))
                        return false;
                }
                else if (expression is not Expr.Call step || Visit(step) is null)
                    return false;
            }

            if (!variablesByName.TryGetValue(returned.Name, out var result))
                return false;

            result.Read(stages.Count);
            foreach (var close in release)
                close.Input.Read(stages.Count);

            var fields = new List<LinearOperand>();
            foreach (var part in state.Items)
            {
                if (part is Expr.Variable source && variablesByName.TryGetValue(source.Name, out var value))
                {
                    value.Read(stages.Count);
                    fields.Add(new(Value: value));
                }
                else if (TryFoldSourceConstant(part, out var literal))
                    fields.Add(new(Literal: literal));
                else
                    return false;
            }

            var bindings = stages.Select(stage => stage.Output).Prepend(initial).ToArray();
            int tag = 0;
            foreach (var binding in bindings)
            {
                if (binding.Last <= binding.Start)
                    continue;

                var used = bindings.Where(other => other.Slot >= 0 && other.Last >= binding.Start)
                    .Select(other => other.Slot).ToHashSet();
                int slot = 0;
                while (used.Contains(slot))
                    slot++;

                binding.Slot = slot;
                tag = Math.Max(tag, slot + 1);
            }

            if (tag >= FirstReservedXRegister || initial.Slot < 0 || result.Slot < 0 || fields.Any(item => item.Value is { Slot: < 0 })
                || release.Any(step => step.Input.Slot < 0))
                return false;

            foreach (var variable in bindings.Where(binding => binding.Slot >= 0))
                variable.Slot = tag - variable.Slot - 1;

            var protectedSlots = release.Select(step => step.Input.Slot).ToHashSet();
            var free = Enumerable.Range(0, tag + 1).Reverse().Where(slot => !protectedSlots.Contains(slot)).ToArray();
            if (free.Length < 3 || stages.Any(stage => stage.Operands.Count(value => value.Fields is not null) > 1
                || stage.Operands.Any(value => value.Fields is { } parts && parts[1].Value is not { Slot: >= 0 })))
                return false;

            int handler = Label();
            int frame = tag + 1;
            EmitFrameAllocation(1, frame);
            ClearDetailSlots(Enumerable.Range(0, frame).Where(slot => slot != initial.Slot).ToArray());
            SaveOutgoingX(0, initial.Slot);
            var at = location;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var current = i == 0 ? initial : stages[i - 1].Output;
                var x = new List<(int, int)>();
                var y = new List<(int, int)>();
                var constants = new List<(int, Term)>();
                for (int j = 0; j < stage.Operands.Length; j++)
                {
                    var argument = stage.Operands[j];
                    if (argument.Fields is { } pair)
                    {
                        EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                        EmitSavedPairList(pair[0].Literal!, pair[1].Value!, current);
                        if (j != 1)
                            x.Add((j, 1));
                    }
                    else if (argument.Value == current)
                    {
                        if (j != 0)
                            x.Add((j, 0));
                    }
                    else if (argument.Value is { } value)
                        y.Add((j, value.Slot));
                    else
                        constants.Add((j, argument.Literal!));
                }

                if (i > 0 && current.Slot >= 0)
                    SaveOutgoingX(0, current.Slot);
                if (i == entry)
                {
                    owner.Op(TryEnter, YRegisterTag, tag);
                    owner.Operand(LabelTag, handler);
                }

                var dead = bindings.Where(value => value.Last == i && value.Slot >= 0).Select(value => value.Slot).Order().ToArray();
                owner.EmitOrderedTailMoves(
                    x,
                    constants,
                    y,
                    dead
                );
                at = EmitBranchCall(stage.Call, at);
            }

            owner.Op(TryEnd, YRegisterTag, tag);
            EmitOwnedRecordHeap(fields.Count + 1 + 3, 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var field in fields)
            {
                if (field.Value is { } value)
                    owner.Operand(YRegisterTag, value.Slot);
                else
                    owner.LiteralOperand(field.Literal!);
            }

            owner.EmitTagMatchTuple(0, (YRegisterTag, result.Slot), (XRegisterTag, 0));
            owner.EmitFrameReturn(frame);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, tag);
            int reasonSlot = free[0];
            int classSlot = free[1];
            int traceSlot = free[2];
            SaveOutgoingX(0, classSlot);
            SaveOutgoingX(1, reasonSlot);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, traceSlot);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, traceSlot, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, reasonSlot), 0, 1);
            owner.EmitConstant(message, 0);
            at = EmitBranchCall(report, at);
            // The handler has no other successors. Compact the remaining
            // values when a cleanup consumes the last reference to a slot.
            var physical = Enumerable.Range(0, frame).ToArray();
            for (int i = 0; i < release.Count; i++)
            {
                var step = release[i];
                ReloadOutgoingY(physical[step.Input.Slot], 0);
                if (!release.Skip(i + 1).Any(next => next.Input == step.Input))
                {
                    var active = release.Skip(i + 1).Select(next => next.Input.Slot)
                        .Concat([classSlot, reasonSlot, traceSlot]).Distinct().ToArray();
                    int remove = frame - active.Length;
                    var holes = Enumerable.Range(remove, active.Length).Reverse()
                        .Where(destination => !active.Any(slot => physical[slot] == destination)).ToArray();
                    int hole = 0;
                    foreach (int slot in active.OrderBy(slot => physical[slot]).ToArray())
                    {
                        if (physical[slot] < remove)
                        {
                            int destination = holes[hole++];
                            owner.MoveRegister(
                                YRegisterTag,
                                physical[slot],
                                YRegisterTag,
                                destination
                            );
                            physical[slot] = destination;
                        }

                        physical[slot] -= remove;
                    }

                    if (remove > 0)
                    {
                        frame -= remove;
                        EmitRangeTrim(remove, frame);
                    }
                }

                at = EmitBranchCall(step.Call, at);
            }

            owner.EmitOrderedTailMoves([], [], [(0, physical[classSlot]), (1, physical[reasonSlot]), (2, physical[traceSlot])]);
            EmitProtectedProjectionTail(raise, frame, at);

            return true;

            void EmitSavedPairList(Term key, LinearBinding member, LinearBinding current)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key);
                // Construction precedes the pending spill of the latest call result.
                if (member == current)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, member.Slot);
                }

                EmitWindowSingleton(XRegisterTag, 1, 1);
            }

            LinearBinding? Visit(Expr.Call call)
            {
                if (!TryResolveOrdinaryCallTarget(call, out _)
                    && !(call.Function == AutoImportNames.ProcessFlag && call.Arguments.Count == 2 && owner.ResolvesErlangBif(call)))
                    return null;

                var arguments = new List<LinearOperand>();
                bool nested = false;
                foreach (var operand in call.Arguments)
                {
                    if (operand is Expr.Variable id && variablesByName.TryGetValue(id.Name, out var value))
                        arguments.Add(new(Value: value));
                    else if (!nested && operand is Expr.Call inner && Visit(inner) is { } previous)
                    {
                        arguments.Add(new(Value: previous));
                        nested = true;
                    }
                    else if (operand is Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [Expr.Literal key, Expr.Variable member]
                        }]
                    } && variablesByName.TryGetValue(member.Name, out var saved))
                        arguments.Add(new(Fields: [new(Literal: key.Value), new(Value: saved)]));
                    else if (TryFoldSourceConstant(operand, out var literal))
                        arguments.Add(new(Literal: literal));
                    else
                        return null;
                }

                foreach (var argument in arguments)
                    argument.Read(stages.Count);

                var output = new LinearBinding(stages.Count + 1);
                stages.Add(new(call, arguments.ToArray(), output));

                return output;
            }
        }
    }
}
