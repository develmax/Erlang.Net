namespace Erlang;

internal sealed partial class BeamRegisterState
{
    // The newest activation can be a leaf without ALLOCATE. Associate each
    // physical Y frame with the continuation depth saved by its ALLOCATE,
    // not the number of logical calls in an exception backtrace.
    internal void WriteBacktrace(
        ProcessStackDump dump,
        BeamLinkedCode code,
        BeamLinkedFunction current,
        int pc,
        bool active,
        Stack<BeamCallContinuation> continuations,
        Stack<BeamCallFrame> callFrames
    )
    {
        using IEnumerator<BeamCallFrame> calls = callFrames.GetEnumerator();
        using IEnumerator<BeamLocalFrame> locals = frames.GetEnumerator();
        bool more = calls.MoveNext();
        int depth = continuations.Count;
        if (active) WriteFunction(current, pc);
        foreach (var continuation in continuations)
        {
            depth--;
            WriteFunction(continuation.Function, continuation.InstructionIndex);
        }

        void WriteFunction(BeamLinkedFunction function, int instruction)
        {
            WriteLocation(function, instruction, false);
            while (more && calls.Current.ContinuationDepth == depth)
            {
                if (!locals.MoveNext())
                    throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
                BeamLocalFrame frame = locals.Current;
                for (int index = 0; index < frame.Slots; index++)
                {
                    BeamRegisterSlot slot = frame.ReadSlot(index);
                    if (slot.Kind == BeamRegisterSlotKind.Handler)
                    {
                        var checkpoint = slot.ReadHandler().Checkpoint;
                        WriteLocation(checkpoint.Function, checkpoint.HandlerInstructionIndex, true);
                    }
                    else
                        dump.Slot(slot.RootGraph());
                }
                more = calls.MoveNext();
            }
        }

        void WriteLocation(BeamLinkedFunction function, int instruction, bool handler)
        {
            int entry = function.FirstInstructionIndex;
            int index = Math.Clamp(instruction, entry, function.EndInstructionIndex - 1);
            int offset = code.Instructions[index].Offset;
            dump.Function(
                function.Module,
                function.Name,
                function.Arity,
                offset,
                offset - code.Instructions[entry].Offset,
                handler
            );
        }
    }
}
