namespace Erlang;

// Genuine native backend state, never an invented OS process or fd stream.
// The child owns data pointers; this row owns VM links, option state, bytes and
// the pending physical acknowledgement. It survives logical close until ACK.
internal sealed class NativeDriverPortRow(
    ErlDriverPortIdentity native,
    PortTerm identity,
    Pid connected,
    PortOpenOptions options
)
{
    internal ErlDriverPortIdentity Native { get; } = native;
    internal PortTerm Identity { get; } = identity;
    internal Pid Connected = connected;
    internal PortOpenOptions Options { get; } = options;
    internal HashSet<Pid> Links { get; } = new() { connected };
    internal PortLineBuffer? Lines = options.LineBytes == 0 ? null : new(options.LineBytes);
    internal Term Data = Term.A(ProcessRegistryAtoms.Undefined);
    internal long InputBytes;
    internal long OutputBytes;
    internal ulong QueuedMessageBytes;
    internal bool ManualBusy;
    internal bool MessageBusy;
    internal bool CheckMessageBusy;
    internal bool MessageLimitsEnabled = options.MessageLowWatermark != ulong.MaxValue;
    internal ulong MessageLow = options.MessageLowWatermark;
    internal ulong MessageHigh = options.MessageHighWatermark;
    internal DriverPortTurn? Turn;
    internal int PreviousStatisticsLane;
    internal Task NativeTurns = Task.CompletedTask;
    internal NativeDistributionBinding? Distribution457;
    internal bool Closing;
    internal bool StopRequested;
    internal Term Reason = Term.A(ProcessExitReasons.Normal);
    internal RuntimeProcessPayload? Reason641;

    internal void SetReason641(Term reason, RuntimeProcessPayload? origin641 = null)
    {
        RuntimeProcessPayload? next641 = origin641?.Borrow641(null);
        RuntimeProcessPayload? previous641 = Reason641;
        Reason = reason;
        Reason641 = next641;
        previous641?.Close641();
    }

    internal void ReleaseReason641()
    {
        RuntimeProcessPayload? previous641 = Reason641;
        Reason641 = null;
        Reason = Nil.Value;
        previous641?.Close641();
    }

    internal List<Exception> LogicalCloseFailures1311 { get; } = new(ErlDriverPortClosureNames.LogicalFailureCapacity);
    internal List<Exception> PhysicalCloseFailures1311 { get; } = new(ErlDriverPortClosureNames.PhysicalFailureCapacity);
    internal bool LogicalStopReceived1311;
    internal bool LogicalClosePublished1311;
    internal bool PhysicallyStopped;
    internal bool OpenResultKnown;
    internal bool OpenSucceeded;
    internal bool NativeReferenceReleased;
    internal int CleanupStatus;
    internal byte[] Command = [];
    internal bool DriverSoftBusy;
    internal ErlDriverChildAttempt? ChildAttempt455;
    internal Task Commands = Task.CompletedTask;
    internal LinkedList<NativeDriverSignal> Signals { get; } = new();
    internal HashSet<Task> SignalResults { get; } = new();
    internal List<Exception> SignalFailures { get; } = new();
    internal TaskCompletionSource? SignalsDrained;
    internal Exception? SignalFailure;
    internal bool SignalsRunning;
    internal TaskCompletionSource SignalsChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Writable = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Closed1311 { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
