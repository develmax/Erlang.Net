using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (byte[] Code, IReadOnlySet<int> Initializations)? ClearConsumedOutgoingRoots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(Move)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var body = decoded.Body;
        var edits = new SortedDictionary<int, int[]>();
        BeamProjectionFlow? flow = null;
        var cleared = new HashSet<(int Index, int Slot)>();
        bool protectedFunction = true;
        for (int call = 0; call < body.Count; call++)
        {
            if (body[call].Definition.Opcode == FunctionInfo)
            {
                protectedFunction = false;
                for (int end = call + 1; body[end].Definition.Opcode is not (FunctionInfo or EndCode); end++)
                {
                    protectedFunction |= body[end].Definition.Opcode is CatchEnter or TryEnter or DebugLine or ExecutableLine;
                }
            }

            if (protectedFunction || body[call] is not
                {
                    Definition.Opcode: LocalCall or ExternalCall,
                    Operands: [var arity, _]
                } || arity.Value.IsZero)
            {
                continue;
            }

            int afterSetup = call;
            while (afterSetup > 0 && body[afterSetup - 1].Definition.Opcode == Line)
            {
                afterSetup--;
            }

            // Calls already preceded by a kill retain their existing schedule.
            var sources = new SortedSet<int>();
            var destinations = new HashSet<int>();
            int setup = afterSetup - 1;
            for (; setup > 0 && body[setup] is
            {
                Definition.Opcode: Move,
                Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
            } && destination.Value < arity.Value && destinations.Add((int)destination.Value); setup--)
            {
                if (source is not { Kind: BeamOperandParameters.Y, TypeIndex: null })
                {
                    continue;
                }

                flow ??= new BeamProjectionFlow(body);
                bool joined = flow.FollowsGuardedEffect(setup);
                if (flow.IsInitialized(setup, source, allowFramePredicates: joined)
                    && flow.IsDead(call, source, allowBadRecordExit: true))
                {
                    sources.Add((int)source.Value);
                }
            }

            // The wait edge ends the lifetime of receive-only roots.
            // In a straight-line timeout continuation the tail frame
            // gives the exact width. Keep every slot read after setup.
            if (setup >= 1 && body[setup].Definition.Opcode == ReceiveTimeout
                && body[setup - 1].Definition.Opcode == WaitTimeout)
            {
                int end = call + 1;
                var live = new HashSet<int>();
                while (end < body.Count && body[end] is
                    { Definition.Opcode: Move, Operands: [var input, { Kind: BeamOperandParameters.X }] })
                {
                    if (input.Kind == BeamOperandParameters.Y)
                    {
                        live.Add((int)input.Value);
                    }
                    end++;
                }

                if (end < body.Count && body[end] is
                    { Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame, Operands: [_, _, var width] }
                    && live.Count > 0)
                {
                    int prefix = live.Min();
                    if (prefix > 0 && prefix + live.Count == width.Value)
                    {
                        sources.UnionWith(Enumerable.Range(0, prefix));
                        // The last move to X0 may follow the kill if its
                        // input survives. The trim solver remaps that input.
                        if (afterSetup > setup + 1 && body[afterSetup - 1].Operands[1].Value.IsZero
                            && (body[afterSetup - 1].Operands[0] is not { Kind: BeamOperandParameters.Y } last
                                || !sources.Contains((int)last.Value)))
                        {
                            afterSetup--;
                        }
                    }
                }
            }

            BeamOperand? spine = null;
            while (setup > 0 && body[setup] is
                {
                    Definition.Opcode: PutList,
                    Operands: [var head, var tail, { Kind: BeamOperandParameters.X, TypeIndex: null } list]
                }
                && (spine is { } needed ? SameProjectionRegister(needed, list)
                    : list.Value < arity.Value && !destinations.Contains((int)list.Value)))
            {
                flow ??= new BeamProjectionFlow(body);
                // The outgoing cons holds these values after their stack slots die.
                foreach (BeamOperand input in new[] { head, tail })
                {
                    if (input is { Kind: BeamOperandParameters.Y, TypeIndex: null }
                        && flow.HasLiveSharedFrameRoot(setup, input, cleared)
                        && flow.IsInitialized(
                            setup,
                            input,
                            allowFramePredicates: true,
                            allowNullaryBifs: true
                        )
                        && flow.IsDead(
                            call,
                            input,
                            allowBadRecordExit: true,
                            allowNullaryBifs: true
                        ))
                    {
                        sources.Add((int)input.Value);
                    }
                }

                // Consecutive constructors may overwrite the same X
                // register. Follow only the tail reaching this cell.
                if (tail is not { Kind: BeamOperandParameters.X, TypeIndex: null })
                {
                    break;
                }

                spine = tail;
                setup--;
            }

            if (sources.Count != 0)
            {
                edits.Add(afterSetup, sources.ToArray());
                foreach (int slot in sources)
                {
                    cleared.Add((call, slot));
                }
            }
        }

        if (edits.Count == 0)
        {
            return null;
        }

        using var output = new MemoryStream(code.Length);
        var initializations = new HashSet<int>();
        int copied = 0;
        foreach (var (index, slots) in edits)
        {
            int insertion = body[index].Offset;
            output.Write(code.Span[copied..insertion]);
            initializations.Add(checked((int)output.Position));
            WriteFrameInitialization(output, slots);
            copied = insertion;
        }

        highestOpcode = Math.Max(highestOpcode, InitYRegisters);
        output.Write(code.Span[copied..]);

        return (output.ToArray(), initializations);
    }
}
