namespace Erlang;

internal sealed partial class BeamRegisterState : IDisposable, IMessageSendSource
{
    private readonly BeamRegisterSlot[] values;
    private readonly Stack<BeamLocalFrame> frames = new();
    private double?[]? floating;
    private readonly ProcessWordExecution? wordStorage;
    private readonly ProcessContext? owningContext;
    private readonly BeamOwnedRoots? ownedRoots;
    private Exception?[]? disposeFailures;

    internal BeamRegisterState() : this(null, null) { }

    internal BeamRegisterState(ProcessWordExecution? words, ProcessContext? context = null)
        : this(words, context, BeamOperandParameters.MaximumRegister) { }

    internal BeamRegisterState(ProcessWordExecution? words, ProcessContext? context, int capacity)
    {
        if (capacity < BeamRegisterCapacity.MinimumCapacity || capacity > BeamOperandParameters.MaximumRegister)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        values = new BeamRegisterSlot[capacity];
        wordStorage = words;
        owningContext = context;
        if (context is not null && context.OwnedExecutionEnabled683)
        {
            // Reserve error storage before acquiring the owned X root frame.
            disposeFailures = new Exception?[1];
            ownedRoots = new(context, values.Length);
        }
    }

    internal IDisposable? EnterWordOperation() => wordStorage?.Enter();

    internal double ReadFloat(BeamOperand operand)
    {
        int index = (int)operand.Value;
        if (index < 0 || index >= BeamOperandParameters.MaximumRegister)
            throw new IndexOutOfRangeException();

        return floating?[index] ?? throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
    }

    internal void WriteFloat(BeamOperand operand, double value)
    {
        if (!double.IsFinite(value))
            throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        int index = (int)operand.Value;
        if (index < 0 || index >= BeamOperandParameters.MaximumRegister)
            throw new IndexOutOfRangeException();
        (floating ??= new double?[BeamOperandParameters.MaximumRegister])[index] = value;
    }

    internal void ClearFloats()
    {
        if (floating is not null) Array.Clear(floating);
    }

    internal int FrameDepth => frames.Count;

    internal void Allocate(int slots) => PushOwnedFrame(new(slots, wordStorage, owningContext));

    private void PushOwnedFrame(BeamLocalFrame frame)
    {
        try
        {
            if (ownedRoots is not null)
            {
                int required = checked(frames.Count + 2); // Incoming Y plus X cleanup.
                if (disposeFailures!.Length < required)
                {
                    int capacity = disposeFailures.Length;
                    int expanded = capacity <= int.MaxValue / 2 ? capacity * 2 : required;
                    disposeFailures = new Exception?[Math.Max(required, expanded)];
                }
            }
            frames.Push(frame);
            owningContext?.PushBeamContinuation();
        }
        catch (Exception primary)
        {
            // The incoming genuine frame is not owned by the stack yet.
            // Capacity/stack growth failure must still release all its loans.
            try
            {
                frame.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    private BeamLocalFrame PopFrame()
    {
        var frame = frames.Pop();
        owningContext?.PopBeamContinuation();

        return frame;
    }

    internal void Deallocate(int slots)
    {
        if (!frames.TryPeek(out BeamLocalFrame? frame) || frame.Slots != slots || frame.HasHandlers)
            throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
        PopFrame().Dispose();
    }

    internal Term ReadY(int index) => frames.Peek().Read(index);

    internal void WriteY(int index, Term value) => frames.Peek().Write(index, value);

    internal void InitializeY(int index) => frames.Peek().InitializeBlank(index);

    internal void Trim(int removed, int remaining)
    {
        if (!frames.TryPeek(out BeamLocalFrame? frame))
            throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
        BeamLocalFrame trimmed = frame.Trim(removed, remaining);
        try
        {
            PopFrame().Dispose();
            PushOwnedFrame(trimmed);
        }
        catch
        {
            trimmed.Dispose();
            throw;
        }
    }

    internal void Write(BeamOperand operand, Term value)
    {
        if (operand.Kind == BeamOperandParameters.Y)
            WriteY((int)operand.Value, value);
        else
            Write((int)operand.Value, value);
    }

    public Term Read(int index) => values[index].ReadTerm();

    public void Write(int index, Term value) => WriteXSlot(index, BeamRegisterSlot.FromTerm(value), true);

    internal BeamRegisterSlot ReadSlot(BeamOperand operand) => operand.Kind switch
    {
        BeamOperandParameters.X => values[(int)operand.Value],
        BeamOperandParameters.Y => frames.Peek().ReadSlot((int)operand.Value),
        _ => throw new InvalidDataException(BeamRegisterProtocolNames.TypedValue)
    };

    internal void WriteSlot(BeamOperand operand, BeamRegisterSlot value)
    {
        value.RequireMovable();
        if (operand.Kind == BeamOperandParameters.Y)
            frames.Peek().WriteSlot((int)operand.Value, value);
        else if (operand.Kind == BeamOperandParameters.X)
            WriteXSlot((int)operand.Value, value, false);
        else
            throw new InvalidDataException(BeamRegisterProtocolNames.TypedValue);
    }

    internal void WriteReceiveMarker(BeamOperand destination, BeamReceiveMarker marker)
        => WriteSlot(destination, BeamRegisterSlot.FromReceiveMarker(marker));

    internal BeamReceiveMarker ReadReceiveMarker(BeamOperand source)
        => ReadSlot(source).ReadReceiveMarker();

    internal void WriteBinaryMatchContext(BeamOperand destination, BeamBinaryMatchContext context)
        => WriteSlot(destination, BeamRegisterSlot.FromBinaryMatchContext(context));

    internal BeamBinaryMatchContext ReadBinaryMatchContext(BeamOperand source)
        => ReadSlot(source).ReadBinaryMatchContext();

    internal void WriteBinaryPosition(BeamOperand destination, BeamBinaryMatchPosition position)
        => WriteSlot(destination, BeamRegisterSlot.FromBinaryPosition(position));

    internal BeamBinaryMatchPosition ReadBinaryPosition(BeamOperand source)
        => ReadSlot(source).ReadBinaryPosition();

    internal Term CaptureArgument(int index)
    {
        BeamRegisterSlot slot = values[index];
        if (slot.Kind == BeamRegisterSlotKind.BinaryMatchContext)
        {
            BeamBinaryMatchContext match = slot.ReadBinaryMatchContext();

            return match.Source.SliceBits(match.Position, match.Source.BitLength - match.Position);
        }

        return slot.ReadTerm();
    }

    internal void CopyRegister(BeamOperand source, BeamOperand destination)
        => WriteSlot(destination, ReadSlot(source));

    internal void SwapRegisters(BeamOperand first, BeamOperand second)
    {
        BeamRegisterSlot beforeFirst = ReadSlot(first);
        BeamRegisterSlot beforeSecond = ReadSlot(second);
        beforeFirst.RequireMovable();
        beforeSecond.RequireMovable();
        using var swapRoots = ownedRoots?.Protect(Term.Tuple(beforeFirst.RootGraph(), beforeSecond.RootGraph()));
        WriteSlot(first, beforeSecond);
        WriteSlot(second, beforeFirst);
    }

    internal void WriteSavedTrace(int index, BeamSavedTrace trace) => WriteXSlot(index, BeamRegisterSlot.FromSavedTrace(trace), false);

    internal BeamSavedTrace ReadSavedTrace(int index) => values[index].ReadSavedTrace();

    internal void WriteExceptionMarkerX(int index, BeamHandlerTag tag)
        => WriteXSlot(index, BeamRegisterSlot.FromHandler(tag), false);

    internal void RequireExceptionMarker(int index, BeamHandlerTag expected)
    {
        if (!ReferenceEquals(values[index].ReadHandler(), expected))
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
    }

    internal void ClearXExcept(params int[] live)
    {
        if (live.Any(index => index < 0 || index >= values.Length))
            throw new InvalidDataException(BeamRegisterNames.Unsupported);
        if (ownedRoots is not null)
        {
            for (int index = 0; index < values.Length; index++)
                if (!live.Contains(index))
                {
                    values[index] = default;
                    ownedRoots.Clear(index);
                }

            return;
        }
        var retained = new BeamRegisterSlot[live.Length];
        for (int index = 0; index < live.Length; index++)
            retained[index] = values[live[index]];
        Array.Clear(values);
        for (int index = 0; index < live.Length; index++)
            values[live[index]] = retained[index];
    }

    internal BeamHandlerTag InstallHandlerY(int index, BeamHandlerCheckpoint checkpoint)
    {
        if (checkpoint.RegisterFrameDepth != frames.Count || frames.Count == 0
            || checkpoint.ContinuationDepth < 0 || checkpoint.CallFrameDepth < 0 || checkpoint.FunctionScopeDepth < 0
            || checkpoint.HandlerInstructionIndex < checkpoint.Function.FirstInstructionIndex
            || checkpoint.HandlerInstructionIndex >= checkpoint.Function.EndInstructionIndex)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);

        return frames.Peek().InstallHandler(index, checkpoint);
    }

    internal BeamHandlerTag ReadHandlerY(int index) => frames.Peek().ReadHandler(index);

    internal void RemoveHandlerY(int index, BeamHandlerTag expected) => frames.Peek().RemoveHandler(index, expected);

    internal void RemoveHandler(BeamHandlerTag expected)
    {
        int index = frames.Peek().FindHandler(expected);
        if (index < 0)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        frames.Peek().RemoveHandler(index, expected);
    }

    internal void UnwindToHandler(BeamHandlerTag expected)
    {
        BeamLocalFrame? target = frames.FirstOrDefault(frame => frame.FindHandler(expected) >= 0);
        int discarded = frames.TakeWhile(frame => !ReferenceEquals(frame, target)).Count();
        if (target is null || expected.Checkpoint.RegisterFrameDepth != frames.Count - discarded)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        // Root must first select the nearest active tag. A live intervening tag
        // indicates inconsistent interpreter handler-stack selection.
        foreach (BeamLocalFrame frame in frames.TakeWhile(frame => !ReferenceEquals(frame, target)))
            if (frame.HasHandlers)
                throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        while (!ReferenceEquals(frames.Peek(), target))
            PopFrame().Dispose();
    }

    public BeamRegisterState Clone()
    {
        var clone = new BeamRegisterState(wordStorage, owningContext, values.Length);
        try
        {
            if (ownedRoots is null)
                Array.Copy(values, clone.values, values.Length);
            else
                for (int index = 0; index < values.Length; index++)
                    if (values[index].Kind != BeamRegisterSlotKind.Uninitialized)
                        clone.WriteXSlot(index, values[index], false);
            if (floating is not null) clone.floating = (double?[])floating.Clone();
            foreach (BeamLocalFrame frame in frames.Reverse())
                clone.PushOwnedFrame(frame.Clone());

            return clone;
        }
        catch
        {
            clone.Dispose();
            throw;
        }
    }

    // Receive-only word snapshot. Legacy Clone above retains eager graph
    // validation for all other callers and unsupported/raw source states.
    internal BeamRegisterState CloneForReceive(ProcessContext? context)
    {
        if (context is null || !ReferenceEquals(owningContext, context) || ownedRoots is null)
            return Clone();
        var clone = new BeamRegisterState(wordStorage, owningContext, values.Length);
        try
        {
            for (int index = 0; index < values.Length; index++)
            {
                BeamRegisterSlot value = values[index];
                if (value.Kind == BeamRegisterSlotKind.Uninitialized) continue;
                if (value.Kind == BeamRegisterSlotKind.Term
                    && ownedRoots.TryShareCurrent(index, value.ReadTerm(), clone.ownedRoots!))
                    clone.values[index] = value;
                else
                    clone.WriteXSlot(index, value, false);
            }
            if (floating is not null) clone.floating = (double?[])floating.Clone();
            foreach (BeamLocalFrame frame in frames.Reverse())
                clone.PushOwnedFrame(frame.CloneForReceive(context));

            return clone;
        }
        catch (Exception primary)
        {
            try
            {
                clone.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    public void CheckLive(int count)
    {
        for (int index = 0; index < count; index++)
            values[index].RequireMovable();
    }

    public void Dispose()
    {
        if (ownedRoots is null)
        {
            while (frames.Count != 0)
                PopFrame().Dispose();
            Array.Clear(values);
            ClearFloats();

            return;
        }
        // PushOwnedFrame reserved one error slot per acquired Y frame plus X.
        // No allocation in these catches can starve a later independent loan.
        int failureCount = 0;
        try
        {
            while (frames.Count != 0)
                try
                {
                    PopFrame().Dispose();
                }
                catch (Exception failure)
                {
                    disposeFailures![failureCount++] = failure;
                }
        }
        finally
        {
            Array.Clear(values);
            ClearFloats();
            try
            {
                ownedRoots.Dispose();
            }
            catch (Exception failure)
            {
                disposeFailures![failureCount++] = failure;
            }
        }
        try
        {
            if (failureCount != 0)
                throw new AggregateException(disposeFailures!.Take(failureCount).Select(error => error!));
        }
        finally
        {
            Array.Clear(disposeFailures!);
        }
    }
}
