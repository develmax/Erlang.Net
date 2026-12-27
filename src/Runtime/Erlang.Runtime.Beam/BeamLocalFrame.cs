namespace Erlang;

internal sealed partial class BeamLocalFrame : IDisposable
{
    private readonly BeamRegisterSlot[]? values;
    private readonly ProcessOwnedWordLease? frameStorage;
    private readonly ProcessWordExecution? wordStorage;
    private readonly int slots;
    private BeamFrameIdentity? identity;
    private int handlerCount;
    private readonly ProcessContext? owningContext;
    private readonly BeamOwnedRoots? ownedRoots;

    internal BeamLocalFrame(int slots) : this(
        slots,
        null,
        null,
        0
    )
    { }

    internal BeamLocalFrame(int slots, ProcessWordExecution? words) : this(
        slots,
        words,
        null,
        0
    )
    { }

    internal BeamLocalFrame(int slots, ProcessWordExecution? words, ProcessContext? context) : this(
        slots,
        words,
        null,
        0,
        context
    )
    { }

    private BeamLocalFrame(
        int slots,
        ProcessWordExecution? words,
        BeamFrameIdentity? identity,
        int handlerCount,
        ProcessContext? context = null
    )
    {
        this.slots = slots;
        wordStorage = words;
        if (words is null)
            values = new BeamRegisterSlot[slots];
        else
            frameStorage = words.Allocate(slots);
        this.identity = identity;
        this.handlerCount = handlerCount;
        owningContext = context;
        try
        {
            if (context is not null && context.OwnedExecutionEnabled683)
            {
                if (frameStorage is not null && slots != 0)
                    context.TermHeap506.EnsureBeamStackCapacity();
                ownedRoots = new(context, slots);
            }
        }
        catch
        {
            if (frameStorage is not null)
                wordStorage!.Release(frameStorage);
            throw;
        }
    }

    internal int Slots => slots;
    internal BeamFrameIdentity? Identity => identity;
    internal bool HasHandlers => handlerCount != 0;

    internal Term Read(int index) => ReadSlot(index).ReadTerm();

    internal void Write(int index, Term value) => WriteSlotCore(index, BeamRegisterSlot.FromTerm(value), true);

    internal void InitializeBlank(int index) => Write(index, Nil.Value);

    internal BeamRegisterSlot ReadSlot(int index) => frameStorage is null
        ? values![index] : BeamRegisterSlot.FromStoredValue(frameStorage.Read(index));

    private void WriteRawSlot(int index, BeamRegisterSlot value, bool adopt = false)
    {
        if (!adopt && value.Kind == BeamRegisterSlotKind.Term && ReadSlot(index).Kind == BeamRegisterSlotKind.Term
            && ReferenceEquals(ReadSlot(index).ReadTerm(), value.ReadTerm())
            && ownedRoots?.KeepsPublishedTerm(index, value.ReadTerm()) == true)
            return;
        BeamRegisterSlot prepared = ownedRoots?.Prepare(index, value, adopt) ?? value;
        try
        {
            if (frameStorage is null)
                values![index] = prepared;
            else
                frameStorage.Write(index, prepared.StoredValue);
            ownedRoots?.Commit(index);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }

    internal void WriteSlot(int index, BeamRegisterSlot value)
        => WriteSlotCore(index, value, false);

    private void WriteSlotCore(int index, BeamRegisterSlot value, bool adopt)
    {
        value.RequireMovable();
        if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        WriteRawSlot(index, value, adopt);
    }

    internal BeamHandlerTag InstallHandler(int index, BeamHandlerCheckpoint checkpoint)
    {
        if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        var tag = new BeamHandlerTag(identity ??= new BeamFrameIdentity(), checkpoint);
        WriteRawSlot(index, BeamRegisterSlot.FromHandler(tag));
        handlerCount++;

        return tag;
    }

    internal BeamHandlerTag ReadHandler(int index)
    {
        BeamHandlerTag tag = ReadSlot(index).ReadHandler();
        if (!ReferenceEquals(tag.Frame, identity))
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);

        return tag;
    }

    internal int FindHandler(BeamHandlerTag tag)
    {
        if (handlerCount == 0 || !ReferenceEquals(tag.Frame, identity))
            return -1;
        for (int index = 0; index < Slots; index++)
            if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler && ReferenceEquals(ReadSlot(index).ReadHandler(), tag))
                return index;

        return -1;
    }

    internal void RemoveHandler(int index, BeamHandlerTag expected)
    {
        if (!ReferenceEquals(ReadHandler(index), expected))
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        WriteRawSlot(index, BeamRegisterSlot.FromTerm(Nil.Value));
        handlerCount--;
    }

    internal BeamLocalFrame Trim(int removed, int remaining)
    {
        if (removed < 0 || remaining < 0 || removed > Slots || Slots - removed != remaining)
            throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
        if (handlerCount != 0)
            for (int index = 0; index < removed; index++)
                if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler)
                    throw new InvalidDataException(BeamOnLoadDiagnostics.Frame);
        var trimmed = new BeamLocalFrame(
            remaining,
            wordStorage,
            identity,
            handlerCount,
            owningContext
        );
        try
        {
            for (int index = 0; index < remaining; index++)
                trimmed.WriteRawSlot(index, ReadSlot(index + removed));

            return trimmed;
        }
        catch
        {
            trimmed.Dispose();
            throw;
        }
    }

    internal BeamLocalFrame Clone()
    {
        var copy = new BeamLocalFrame(
            Slots,
            wordStorage,
            identity,
            handlerCount,
            owningContext
        );
        try
        {
            for (int index = 0; index < Slots; index++)
                copy.WriteRawSlot(index, ReadSlot(index));

            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    internal BeamLocalFrame CloneForReceive(ProcessContext context)
    {
        if (!ReferenceEquals(owningContext, context) || ownedRoots is null)
            return Clone();
        var copy = new BeamLocalFrame(
            Slots,
            wordStorage,
            identity,
            handlerCount,
            owningContext
        );
        try
        {
            for (int index = 0; index < Slots; index++)
            {
                BeamRegisterSlot value = ReadSlot(index);
                // Fresh managed/native cells are already uninitialized. A
                // blank slot has no Term graph or mirror custody to publish.
                if (value.Kind == BeamRegisterSlotKind.Uninitialized) continue;
                if (value.Kind == BeamRegisterSlotKind.Term
                    && ownedRoots.TryShareCurrent(index, value.ReadTerm(), copy.ownedRoots!))
                {
                    if (copy.frameStorage is null) copy.values![index] = value;
                    else copy.frameStorage.Write(index, value.StoredValue);
                }
                else
                    copy.WriteRawSlot(index, value);
            }

            return copy;
        }
        catch (Exception primary)
        {
            try
            {
                copy.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    public void Dispose()
    {
        Exception? storeFailure = null, rootFailure = null;
        try
        {
            if (frameStorage is not null)
                wordStorage!.Release(frameStorage);
            else
                Array.Clear(values!);
        }
        catch (Exception failure)
        {
            storeFailure = failure;
        }
        try
        {
            ownedRoots?.Dispose();
        }
        catch (Exception failure)
        {
            rootFailure = failure;
        }
        // Both actual releases ran before any aggregate allocation.
        BeamRootFrame.ThrowCleanup(storeFailure, rootFailure);
    }
}
