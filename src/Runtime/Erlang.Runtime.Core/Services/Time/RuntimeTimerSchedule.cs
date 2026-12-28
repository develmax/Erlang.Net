namespace Erlang;

// Only the duration and its monotonic origin live here. The managed timer,
// callback and pending message retain their own retirement protocols.
// RuntimeTimers serializes access under the runtime gate. Once detached,
// the record remains live until the last timer callback has returned.
internal sealed unsafe class RuntimeTimerSchedule : IDisposable
{
    private struct State
    {
        internal long Milliseconds;
        internal long Started;
    }

    private readonly NativeAllocationArena storage;
    private nint pointer;

    internal RuntimeTimerSchedule(NativeAllocationArena storage, long milliseconds, long started)
    {
        this.storage = storage;
        pointer = storage.Allocate(AllocatorGatherNames.TimerType, (ulong)sizeof(State));
        *(State*)pointer = new State { Milliseconds = milliseconds, Started = started };
        GC.KeepAlive(this);
    }

    ~RuntimeTimerSchedule() => Release();

    internal long Milliseconds
    {
        get
        {
            long result = Current.Milliseconds;
            GC.KeepAlive(this);

            return result;
        }
        set
        {
            Current.Milliseconds = value;
            GC.KeepAlive(this);
        }
    }

    internal long Started
    {
        get
        {
            long result = Current.Started;
            GC.KeepAlive(this);

            return result;
        }
        set
        {
            Current.Started = value;
            GC.KeepAlive(this);
        }
    }

    private ref State Current
    {
        get
        {
            ObjectDisposedException.ThrowIf(pointer == 0, this);

            return ref *(State*)pointer;
        }
    }

    private void Release()
    {
        nint owned = Interlocked.Exchange(ref pointer, 0);
        if (owned != 0)
            storage.Release(owned);
    }

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }
}
