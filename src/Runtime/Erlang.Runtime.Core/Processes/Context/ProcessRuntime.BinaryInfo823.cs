namespace Erlang;

public sealed partial class ProcessRuntime
{
    private ProcessInfoOwnerData? CaptureLiveOwnerData(ProcessContext observed, IReadOnlyList<ProcessInfoItem> keys, bool self)
    {
        if (!Live()) return null;
        try
        {
            return observed.CaptureOwnerData(keys, self);
        }
        catch (ObjectDisposedException)
        {
            // Preserve death precedence, without hiding a live heap failure.
            if (!Live()) return null;
            throw;
        }

        bool Live()
        {
            lock (gate)
                return !observed.Terminated && processes.TryGetValue(observed.Self, out var current)
                    && ReferenceEquals(current, observed);
        }
    }

    private void QueueBinaryInfo823(ProcessContext owner, ProcessInfoRequest request)
    {
        if (!System.Threading.Monitor.IsEntered(gate))
            throw new InvalidOperationException(ProcessBinaryInfoNames.InvalidAdmission);
        var admission = new PendingBinaryInfoAdmission(this, owner, request);
        owner.DeferredSignalDrain ??= new();
        if (!owner.Mailbox.TrySendDeferred606(
            admission.Prepare,
            admission.Release,
            null,
            null
        ))
        {
            owner.PendingInfoRequests.Remove(request);
            ReplyProcessInfo(request, ProcessInfoAtoms.Undefined, owner.Self);
        }
    }

    internal DeferredMailboxAdmission? PrepareBinaryInfo823(PendingBinaryInfoAdmission admission)
    {
        RequireBinaryInfoCapture822();
        ProcessContext owner = admission.Owner;
        ProcessInfoRequest request = admission.Request;
        lock (gate)
        {
            if (!ReferenceEquals(admission.Runtime, this))
                throw new InvalidOperationException(ProcessBinaryInfoNames.InvalidAdmission);
            if (!Current()) return null;
        }
        ProcessInfoOwnerData? ownerData = null;
        Exception? failure = null;
        try
        {
            // Only projected values escape H. No request snapshot/graph is
            // touched while cancellation or termination can win under R.
            ownerData = owner.CaptureOwnerData(request.Keys, false);
        }
        catch (Exception error)
        {
            failure = error;
        }
        lock (gate)
        {
            if (!Current()) return null;
            owner.PendingInfoRequests.Remove(request);
            if (failure is not null) request.Snapshot601.Failure = failure;
            else FillProcessInfoSnapshot601(
                request.Snapshot601,
                owner.Self,
                request.Keys,
                request.Singleton,
                ownerData
            );
            owner.ChargeProcessInfoSignal();
            PublishProcessInfoReply601(request, owner.Self);
        }

        // Existing deferred completion removes the actual ordering marker.
        return null;

        bool Current() => !owner.Terminated && !IsHaltRequested
            && processes.TryGetValue(owner.Self, out var actual) && ReferenceEquals(actual, owner)
            && owner.PendingInfoRequests.Contains(request);
    }
}
