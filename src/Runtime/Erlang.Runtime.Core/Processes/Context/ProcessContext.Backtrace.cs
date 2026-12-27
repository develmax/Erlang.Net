namespace Erlang;

public sealed partial class ProcessContext
{
    private GuestStackScope? guestStack;
    internal bool InBeamExecution => guestStack is not null && RuntimeActorExecutionTurn.IsOwnedBy(this);
    internal volatile bool Sensitive;

    // The physical register file belongs to the current scheduler turn. A
    // diagnostic host or a dirty signal handler can only inspect immutable
    // execution frames. No slot value or borrowed backing escapes the turn.
    internal IDisposable ObserveGuestStack(Action<ProcessStackDump> write)
    {
        var current = new GuestStackScope(this, guestStack, write);
        guestStack = current;

        return current;
    }

    private Term CaptureBacktrace(bool self)
    {
        if (Sensitive) return BitString.FromOwnedBytes([]);
        var dump = new ProcessStackDump(Runtime);
        if (self) dump.Function(ErlangModuleNames.Module, ProcessInfoNames.Function, 2);
        if (RuntimeActorExecutionTurn.IsOwnedBy(this) && guestStack is { } stack)
        {
            for (var frame = stack; frame is not null; frame = frame.Previous)
                frame.Write(dump);
        }
        else
        {
            bool first = true;
            foreach (var frame in SnapshotDisplayFrames())
            {
                if (!(first && self && frame.Module == ErlangModuleNames.Module
                    && frame.Function == ProcessInfoNames.Function && frame.Arity == 2))
                    dump.Function(frame.Module, frame.Function, frame.Arity);
                first = false;
            }
        }

        return dump.Finish();
    }

    private sealed class GuestStackScope(
        ProcessContext owner,
        GuestStackScope? previous,
        Action<ProcessStackDump> write
    ) : IDisposable
    {
        internal GuestStackScope? Previous { get; } = previous;

        internal void Write(ProcessStackDump dump) => write(dump);

        public void Dispose()
        {
            if (ReferenceEquals(owner.guestStack, this)) owner.guestStack = Previous;
        }
    }
}
