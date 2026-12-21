namespace Erlang;

internal sealed partial class NativeDriverPortRegistry : IErlDriverPortHost, IErlDriverPortTaskParent
{
    private readonly ProcessRuntime runtime;
    private readonly object gate;
    private readonly RuntimeDdllParent drivers;
    private readonly DriverDispatcherLease dispatcher;
    private readonly Dictionary<ErlDriverPortIdentity, NativeDriverPortRow> native = new();
    private readonly Dictionary<PortTerm, NativeDriverPortRow> ports = new();

    internal NativeDriverPortRegistry(
        ProcessRuntime runtime,
        object gate,
        RuntimeDdllParent drivers,
        DriverDispatcherLease dispatcher
    )
    {
        this.runtime = runtime;
        this.gate = gate;
        this.drivers = drivers;
        this.dispatcher = dispatcher;
    }

    private NativeDriverPortRow? Find(ErlDriverPortIdentity identity)
        => native.GetValueOrDefault(identity);

    public int Failure(
        ErlDriverPortIdentity identity,
        Term reason,
        bool eof,
        bool unlink
    )
    {
        lock (gate)
        {
            var row = Find(identity);
            if (row is null || row.PhysicallyStopped) return -1;
            if (unlink)
            {
                row.Links.Remove(row.Connected);
                runtime.RemoveDriverConnectedLink422(row.Connected, row.Identity);
            }
            if (eof)
                foreach (Term line in NativeDriverPortOutput.Flush(row)) Deliver(row, line);
            if (eof && row.Options.Eof && !row.Closing)
            {
                runtime.SendPortNotification(row.Connected, Term.Tuple(row.Identity, Term.A(PortNames.Eof)));

                return 0;
            }
            // Staging only. Child stops after its current callback; do not send
            // ClosePort recursively from this reverse callback.
            row.Closing = true;
            row.SetReason641(eof ? Term.A(ProcessExitReasons.Normal) : reason);
            row.Writable.TrySetResult();

            return 0;
        }
    }

    public void SetBusy(ErlDriverPortIdentity identity, bool busy)
    {
        lock (gate)
        {
            var row = Find(identity);
            if (row is null || row.PhysicallyStopped) return;
            row.ManualBusy = busy;
            if (!busy && !row.MessageBusy) row.Writable.TrySetResult();
            if (busy && row.Writable.Task.IsCompleted)
                row.Writable = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public ErlDriverBusyLimits BusyLimits(ErlDriverPortIdentity identity, ulong? lowValue, ulong? highValue)
    {
        lock (gate)
        {
            var row = Find(identity);
            if (row is null || row.PhysicallyStopped || !row.MessageLimitsEnabled)
                return new(ulong.MaxValue, ulong.MaxValue);
            ulong low = lowValue ?? 0, high = highValue ?? 0;
            if (low == ulong.MaxValue || high == ulong.MaxValue)
            {
                row.MessageLimitsEnabled = false;
                row.MessageBusy = false;
                row.CheckMessageBusy = false;
                if (!row.ManualBusy) row.Writable.TrySetResult();

                return new(low, high); // exact source in/out pointer values on disable.
            }
            bool written = false;
            if (low == 0) low = row.MessageLow;
            else
            {
                if (row.MessageHigh < low) row.MessageHigh = low;
                row.MessageLow = low;
                written = true;
            }
            if (high == 0) high = row.MessageHigh;
            else
            {
                if (low > high) row.MessageLow = low = high;
                row.MessageHigh = high;
                written = true;
            }
            if (written)
            {
                if (row.QueuedMessageBytes > high)
                {
                    row.MessageBusy = true;
                    if (row.Writable.Task.IsCompleted) row.Writable = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                else if (row.QueuedMessageBytes < low) row.CheckMessageBusy = true;
            }

            return new(low, high);
        }
    }

    public int ConsumeTimeslice(ErlDriverPortIdentity identity, int percent)
    {
        lock (gate)
        {
            var row = Find(identity);
            if (row is null || row.PhysicallyStopped) return -1;
            var turn = row.Turn ?? throw new NotSupportedException(DriverPortDispatchNames.OutsidePortTurn);

            return turn.Consume(percent);
        }
    }

    public int LockDriver(ErlDriverPortIdentity identity)
    {
        lock (gate)
            return Find(identity) is { PhysicallyStopped: false } ? drivers.LockDriver(identity.Driver) : -1;
    }

    public Task Dispatch(ErlDriverPortIdentity identity, Func<Task> callback)
    {
        lock (gate)
            if (Find(identity) is not { PhysicallyStopped: false })
                throw new InvalidDataException(DriverParentWireNames.Invalid);

        // Closing ports remain eligible for async_free/stop cleanup until ACK.
        return DispatchTurn(identity, callback);
    }

    private void Deliver(NativeDriverPortRow row, Term data)
        => runtime.SendPortNotification(row.Connected,
            Term.Tuple(row.Identity, Term.Tuple(Term.A(PortNames.Data), data)));

    internal void Output(ErlDriverPortIdentity identity, ErlDriverOutput output)
    {
        lock (gate)
        {
            var row = Find(identity) ?? throw new InvalidDataException(DriverParentWireNames.Invalid);
            if (row.PhysicallyStopped) throw new InvalidDataException(DriverParentWireNames.Invalid);
            if (row.Closing) return; // pinned driver_output returns success, discards closing data.
            if (row.Distribution457 is { } binding)
            {
                byte[] packet = NativeDistributionInput.Copy(output);
                row.InputBytes = checked(row.InputBytes + packet.LongLength);
                runtime.Statistics.RecordInputBytes(packet.LongLength);
                binding.Accept(packet);

                return;
            }
            long count = checked(output.Header.LongLength + (output.Kind == ErlDriverOutputKind.Vector
                ? output.Segments!.Sum(segment => segment.LongLength) : output.Body.LongLength));
            row.InputBytes = checked(row.InputBytes + count);
            runtime.Statistics.RecordInputBytes(count);
            foreach (Term data in NativeDriverPortOutput.Data(row, output)) Deliver(row, data);
        }
    }
}
