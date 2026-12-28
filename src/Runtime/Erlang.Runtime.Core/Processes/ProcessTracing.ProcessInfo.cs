namespace Erlang;

internal sealed partial class ProcessTracing
{
    // F_TRACE_FLAG and F_TIMESTAMP_MASK in erts/emulator/beam/erl_process.h.
    private const int TimestampBits = 3;
    private const int WallTime = 1;
    private const int StrictMonotonicTime = 2;
    private const int MonotonicTime = 4;
    private const int SendFlag = 1 << (TimestampBits + 1);
    private const int ReceiveFlag = 1 << (TimestampBits + 2);
    private const int CallsFlag = 1 << (TimestampBits + 7);
    private const int ArityFlag = 1 << (TimestampBits + 12);

    internal int ProcessInfoFlags(Pid pid)
    {
        lock (gate)
        {
            ProcessTraceFlags flags = Current(pid)?.Flags ?? ProcessTraceFlags.None;
            foreach (var session in namedSessions425)
            {
                if (session.Alive)
                    flags |= session.Tracing.Current(pid)?.Flags ?? ProcessTraceFlags.None;
            }
            int mask = 0;
            if ((flags & ProcessTraceFlags.Send) != 0)
                mask |= SendFlag;
            if ((flags & ProcessTraceFlags.Receive) != 0)
                mask |= ReceiveFlag;
            if ((flags & ProcessTraceFlags.Call) != 0)
                mask |= CallsFlag;
            if ((flags & ProcessTraceFlags.Arity) != 0)
                mask |= ArityFlag;
            if ((flags & ProcessTraceFlags.Timestamp) != 0)
                mask |= WallTime;
            if ((flags & ProcessTraceFlags.MonotonicTimestamp) != 0)
                mask |= MonotonicTime;
            if ((flags & ProcessTraceFlags.StrictMonotonicTimestamp) != 0)
                mask |= StrictMonotonicTime;

            return mask;
        }
    }
}
