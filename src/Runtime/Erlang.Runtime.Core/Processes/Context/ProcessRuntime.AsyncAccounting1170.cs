namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal Task<RuntimeAsyncAccountingCapture?> CaptureAsyncAccounting1170Async(ProcessContext caller, ulong epoch)
    {
        RuntimeDriverFrontend? frontend;
        RuntimeAsyncAccountingFrontendLease? lease;
        lock (gate)
        {
            RequireEtsFoundationActor(caller);
            caller.Cancellation.ThrowIfCancellationRequested();
            if (epoch == 0) throw new ArgumentOutOfRangeException(nameof(epoch));
            frontend = driverFrontendClosing422 ? null : driverFrontend422;
            lease = frontend?.TryAcquireAsyncAccounting1170();
        }
        // Statistics never starts/awaits an installing backend or invents rows.
        if (frontend is null || lease is null) return Task.FromResult<RuntimeAsyncAccountingCapture?>(null);

        return CreateAsyncAccounting1170(
            frontend,
            lease,
            epoch,
            caller.Cancellation
        );
    }

    private static Task<RuntimeAsyncAccountingCapture?> CreateAsyncAccounting1170(
        RuntimeDriverFrontend frontend,
        RuntimeAsyncAccountingFrontendLease lease,
        ulong epoch,
        CancellationToken cancellation
    )
    {
        RuntimeAsyncAccountingCapture? captured = null;
        TaskCompletionSource<bool>? start = null;
        try
        {
            start = new(TaskCreationOptions.RunContinuationsAsynchronously);
            captured = new(frontend, lease, epoch);
            Task<RuntimeAsyncAccountingCapture?> producer = CreateAsyncAccountingCore1170(captured, start.Task, cancellation);
            if (producer.IsFaulted) producer.GetAwaiter().GetResult();
            start.TrySetResult(true);

            return producer;
        }
        catch (Exception primary)
        {
            start?.TrySetResult(false);

            return FailedAsyncAccountingPreparation1170(captured, lease, primary);
        }
    }

    private static async Task<RuntimeAsyncAccountingCapture?> CreateAsyncAccountingCore1170(
        RuntimeAsyncAccountingCapture captured, Task<bool> start, CancellationToken cancellation)
    {
        if (!await start.ConfigureAwait(false)) return null;
        try
        {
            await captured.Initialize1170Async(cancellation).ConfigureAwait(false);

            return captured;
        }
        catch (Exception primary)
        {
            try
            {
                await captured.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    private static async Task<RuntimeAsyncAccountingCapture?> FailedAsyncAccountingPreparation1170(
        RuntimeAsyncAccountingCapture? captured, RuntimeAsyncAccountingFrontendLease lease, Exception primary)
    {
        try
        {
            if (captured is not null) await captured.DisposeAsync().ConfigureAwait(false);
            else lease.Dispose();
        }
        catch (Exception cleanup)
        {
            throw new AggregateException(primary, cleanup);
        }
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(primary).Throw();

        return null;
    }

    internal bool IsAsyncAccountingCaptureCurrent1170(RuntimeAsyncAccountingCapture? capture)
    {
        lock (gate)
        {
            var frontend = driverFrontendClosing422 ? null : driverFrontend422;
            bool ready = frontend?.IsReadyAsyncAccounting1170() == true;

            return capture is null ? !ready
                : ready && ReferenceEquals(capture.FrontendIdentity1170, frontend) && capture.IsOpen1170;
        }
    }
}
