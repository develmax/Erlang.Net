using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ReorderFinalLineLocations(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (lines.Count < 2 || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var firstUse = new HashSet<int>();
        bool reordered = false;
        foreach (BeamInstruction instruction in body)
        {
            if (instruction.Definition.Opcode is DebugLine or ExecutableLine)
            {
                return null;
            }

            if (instruction is not { Definition.Opcode: Line, Operands: [var location] } || location.Value.IsZero)
            {
                continue;
            }

            if (location.Value < 0 || location.Value > lines.Count)
            {
                return null;
            }

            int index = (int)location.Value;
            if (firstUse.Add(index))
            {
                reordered |= index != firstUse.Count;
            }
        }

        // beam_asm assigns line locations when visiting final instructions.
        return reordered ? RebuildLineTable(code.ToArray(), labelCount) : null;
    }

    private static bool EmbedsSourceLocation(BeamInstruction next) =>
        IsTrimBlockBif(next)
        || next.Definition.Opcode is Allocate or AllocateHeap or TestHeap or Move or PutList or PutTuple
            or GetTupleElement or GetHead or GetTail or RemoveMessage or FloatMove or FloatConvert or Swap or MakeFun
        || next.Definition.Opcode is PutMapAssoc or PutMapExact && next.Operands[0].Kind == BeamOperandParameters.Failure;

    // beam_jump:classify_labels/3 assigns a monotonically increasing
    // region number at each handler boundary. A shared label has the
    // set of all incoming regions, not the region of its physical block.
    private static Dictionary<int, HashSet<int>> ReadLineScopes(
        IReadOnlyList<BeamInstruction> body, int start, int end)
    {
        var scopes = new Dictionary<int, HashSet<int>>();
        int region = 0;
        for (int index = start; index < end; index++)
        {
            var instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is TryEnter or CatchEnter or CatchEnd or TryEnd or TryCase or TryCaseEnd)
            {
                region++;
            }

            // Local calls name a function entry, not a branch target.
            if (opcode is Label or LocalCall or TailLocalCall or TailLocalCallWithFrame)
            {
                continue;
            }
            foreach (var target in instruction.Operands)
            {
                if (target.Kind != BeamOperandParameters.Label || target.Value.IsZero)
                {
                    continue;
                }
                int label = (int)target.Value;
                if (!scopes.TryGetValue(label, out var incoming))
                {
                    scopes[label] = incoming = [];
                }
                incoming.Add(region);
            }
        }

        return scopes;
    }

    private ReadOnlyMemory<byte> RemoveRepeatedLines(ReadOnlyMemory<byte> code, int labelCount) =>
        RemoveRepeatedCodeLocations(code, labelCount, removeCallLocations: true);

    private ReadOnlyMemory<byte> RemoveRepeatedCodeLocations(
        ReadOnlyMemory<byte> code,
        int labelCount,
        bool removeCallLocations
    )
    {
        if (DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return code;
        }

        // Debug and executable source markers have separate location references.
        bool hasExecutionMarkers = body.Any(instruction => instruction.Definition.Opcode is DebugLine or ExecutableLine);
        var safeImports = !hasExecutionMarkers ? ReadLocationNeutralExternalImports() : [];
        var starts = new List<int>();
        for (int index = 0; index + 1 < body.Count; index++)
        {
            if (body[index].Definition.Opcode != FunctionInfo)
            {
                continue;
            }

            // The function's source location is emitted before its func_info.
            int start = index;
            while (start > 0 && body[start - 1].Definition.Opcode is Line or DebugLine or ExecutableLine)
            {
                start--;
            }

            starts.Add(start > 0 && body[start - 1].Definition.Opcode == Label ? start - 1 : start);
        }

        starts.Add(body.Count - 1);
        using var output = new MemoryStream();
        int copied = 0;
        int removed = 0;
        bool moved = false;
        bool removedCallLine = false;
        BeamProjectionFlow? flow = null;
        for (int function = 0; function + 1 < starts.Count; function++)
        {
            int start = starts[function];
            int end = starts[function + 1];
            // Exception-handler functions can require a fresh position at a labeled continuation.
            bool hasHandler = body.Skip(start).Take(end - start)
                .Any(instruction => instruction.Definition.Opcode is TryEnter or CatchEnter);
            var closedHandlerLines = !removeCallLocations && hasHandler && !hasExecutionMarkers
                && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                ? ReadClosedHandlerTailCallLines(
                    body,
                    start,
                    end,
                    ref flow
                ) : null;
            if (!removeCallLocations && closedHandlerLines is null && (hasHandler
                || hasExecutionMarkers && body.Skip(start).Take(end - start)
                    .Any(instruction => instruction.Definition.Opcode is DebugLine or ExecutableLine)))
            {
                continue;
            }

            // beam_block embeds lines that precede block instructions.
            // beam_jump adds the label's incoming exception scopes only to
            // lines still outside the block. beam_z compares the annotated
            // locations before beam_asm drops the scope from the line table.
            // Only the trailing exception blocks already have their final
            // order. A normal continuation may be threaded or moved later.
            int suffix = hasHandler ? FindTrailingExceptionBlocks(body, start, end) : end;
            var scopes = hasHandler ? ReadLineScopes(body, start, end) : null;
            HashSet<int>? currentScope = null;
            HashSet<int>? previousScope = null;
            int? previousLine = null;
            for (int index = start; index < end; index++)
            {
                BeamInstruction instruction = body[index];
                byte opcode = instruction.Definition.Opcode;
                if (opcode is DebugLine or ExecutableLine || hasHandler && opcode == FunctionInfo)
                {
                    previousLine = null;
                    previousScope = null;
                }
                else if (opcode == Label && scopes is not null)
                {
                    currentScope = scopes.GetValueOrDefault((int)instruction.Operands[0].Value);
                    if (index <= suffix || currentScope is null || previousScope is null)
                    {
                        previousLine = null;
                    }
                }
                else if (opcode == Line)
                {
                    int line = (int)instruction.Operands[0].Value;
                    // A local tail call discards its caller. OTP's call_line/3 omits that caller's location.
                    bool redundantCallLine = closedHandlerLines?.Contains(index) == true
                        || removeCallLocations && !hasHandler && !hasExecutionMarkers && index + 1 < end
                            && (body[index + 1].Definition.Opcode is TailLocalCall or TailLocalCallWithFrame
                                || safeImports.Count > 0 && CanDropSafeCallLine(body, index + 1, safeImports));
                    var scope = currentScope is not null && index + 1 < end && !EmbedsSourceLocation(body[index + 1])
                        ? currentScope : null;
                    bool sameScope = scope == previousScope
                        || scope is not null && previousScope is not null && scope.SetEquals(previousScope);
                    if (redundantCallLine || (removeCallLocations || !hasHandler) && line == previousLine && sameScope)
                    {
                        output.Write(code.Span[copied..instruction.Offset]);
                        copied = body[index + 1].Offset;
                        removed++;
                        removedCallLine |= redundantCallLine;
                    }
                    // The first sweep can leave the inherited location on
                    // the producer until late stack trims have been applied.
                    else if (!removeCallLocations && !hasHandler && safeImports.Count != 0 && index + 1 < end
                        && ReadListCallLocationTarget(
                            body,
                            index + 1,
                            end,
                            safeImports
                        ) is int target)
                    {
                        output.Write(code.Span[copied..instruction.Offset]);
                        output.Write(code.Span[body[index + 1].Offset..body[target].Offset]);
                        output.Write(code.Span[instruction.Offset..body[index + 1].Offset]);
                        copied = body[target].Offset;
                        moved = true;
                    }

                    if (!redundantCallLine)
                    {
                        previousLine = line;
                        previousScope = scope;
                    }
                }
            }
        }

        if (removed == 0 && !moved)
        {
            return code;
        }

        output.Write(code.Span[copied..]);
        lineInstructions -= removed;

        byte[] rewritten = output.ToArray();

        return removedCallLine ? RebuildLineTable(rewritten, labelCount) : rewritten;
    }
}
