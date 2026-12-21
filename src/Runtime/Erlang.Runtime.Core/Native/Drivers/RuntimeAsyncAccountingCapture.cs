namespace Erlang;

// A real parent/frontend + authenticated child capture. Never a physical-thread
// registration, collector promotion, or lazily created backend.
internal sealed class RuntimeAsyncAccountingCapture : IAsyncDisposable
{
    private readonly object gate = new();
    private readonly RuntimeDriverFrontend frontend;
    private readonly RuntimeAsyncAccountingFrontendLease frontendLease;
    private readonly ulong epoch;
    private readonly TaskCompletionSource<bool> disposeRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task disposal;
    private readonly TaskCompletionSource<bool> initializeRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task initialization;
    private CancellationToken initializeCancellation;
    private bool initializeStarted;
    private ErlDriverAsyncAccountingCaptureReply? metadata;
    private Task? running;
    private string? appliedAction;
    private bool submitted, applied, appliedSuccessfully, finished, busy, disposing, failed, aborted;
    private Exception? lastFailure;

    internal RuntimeAsyncAccountingCapture(RuntimeDriverFrontend frontend,
        RuntimeAsyncAccountingFrontendLease frontendLease, ulong epoch)
    {
        this.frontend = frontend;
        this.frontendLease = frontendLease;
        this.epoch = epoch;
        RuntimeAsyncAccountingCodec.RequireFrameBudget(frontend.AsyncAccountingExpectedCount1170,
            frontend.AsyncAccountingMaximumFrame1170);
        // Allocate/register first async suspension before any capture RPC.
        disposal = DisposeCore1170Async();
        if (disposal.IsFaulted) disposal.GetAwaiter().GetResult();
        initialization = InitializeCore1170Async();
        if (initialization.IsFaulted) initialization.GetAwaiter().GetResult();
    }

    internal object FrontendIdentity1170 => frontend;
    internal int Count
    {
        get
        {
            lock (gate) return checked((int)RequireMetadata1170().Count);
        }
    }
    internal string Generation1170
    {
        get
        {
            lock (gate) return RequireMetadata1170().Generation;
        }
    }
    internal bool IsOpen1170
    {
        get
        {
            lock (gate) return metadata is not null && !disposing && !failed;
        }
    }

    private ErlDriverAsyncAccountingCaptureReply RequireMetadata1170()
        => metadata ?? throw RuntimeAsyncAccountingCodec.Invalid();

    internal Task Initialize1170Async(CancellationToken cancellation)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposing, this);
            if (initializeStarted) throw RuntimeAsyncAccountingCodec.Invalid();
            initializeStarted = true;
            initializeCancellation = cancellation;
        }
        initializeRequested.TrySetResult(true);

        return initialization;
    }

    private async Task InitializeCore1170Async()
    {
        if (!await initializeRequested.Task.ConfigureAwait(false)) return;
        CancellationToken cancellation = initializeCancellation;
        byte[] input = ErlDriverPrimitiveWire.Encode(new ErlDriverAsyncAccountingCaptureRequest(
            ErlDriverAsyncAccountingWireNames.Version, ErlDriverAsyncAccountingWireNames.Profile, epoch));
        cancellation.ThrowIfCancellationRequested();
        // From this admission cutpoint responses cannot be abandoned. Root has
        // already bound this Capture Task into actual request physical custody.
        lock (gate) submitted = true;
        try
        {
            byte[] response = await frontend.RequestAsyncAccounting1170(
                ErlDriverHostOperation.AsyncAccountingCapture1151, input).ConfigureAwait(false);
            var captured = RuntimeAsyncAccountingCodec.Decode<ErlDriverAsyncAccountingCaptureReply>(response);
            RuntimeAsyncAccountingCodec.Capture(captured, epoch, frontend.AsyncAccountingExpectedCount1170);
            lock (gate) metadata = captured;
        }
        catch (Exception failure)
        {
            lock (gate)
            {
                failed = true;
                lastFailure = failure;
            }
            throw;
        }
    }

    internal Task<RuntimeMicrostateSnapshot[]> ApplyAsync(RuntimeMicrostateAction action)
    {
        string selected = RuntimeAsyncAccountingCodec.Action(action);
        ErlDriverAsyncAccountingCaptureReply captured;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposing || failed, this);
            captured = RequireMetadata1170();
        }
        byte[] input = ErlDriverPrimitiveWire.Encode(new ErlDriverAsyncAccountingControlRequest(
            captured.Version,
            captured.Profile,
            captured.Epoch,
            captured.Generation,
            captured.Token,
            selected
        ));
        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<RuntimeMicrostateSnapshot[]> producer = ApplyCore1170Async(
            start.Task,
            input,
            captured,
            selected
        );
        if (producer.IsFaulted) producer.GetAwaiter().GetResult();
        try
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposing || failed, this);
                if (busy || applied) throw RuntimeAsyncAccountingCodec.Invalid();
                applied = true;
                appliedAction = selected;
                busy = true;
                running = producer;
            }
        }
        catch
        {
            start.TrySetResult(false);
            throw;
        }
        start.TrySetResult(true);

        return producer;
    }

    private async Task<RuntimeMicrostateSnapshot[]> ApplyCore1170Async(
        Task<bool> start,
        byte[] input,
        ErlDriverAsyncAccountingCaptureReply captured,
        string action
    )
    {
        if (!await start.ConfigureAwait(false)) return [];
        try
        {
            byte[] response = await frontend.RequestAsyncAccounting1170(
                ErlDriverHostOperation.AsyncAccountingApply1151, input).ConfigureAwait(false);
            var reply = RuntimeAsyncAccountingCodec.Decode<ErlDriverAsyncAccountingApplyReply>(response);
            RuntimeMicrostateSnapshot[] rows = RuntimeAsyncAccountingCodec.Rows(reply, captured, action);
            lock (gate) appliedSuccessfully = true;

            return rows;
        }
        catch (Exception failure)
        {
            lock (gate)
            {
                failed = true;
                lastFailure = failure;
            }
            try
            {
                await Abort1170Async(failure).ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }
            throw;
        }
        finally
        {
            lock (gate) busy = false;
        }
    }

    internal Task FinishAsync(RuntimeMicrostateAction action)
    {
        string selected = RuntimeAsyncAccountingCodec.Action(action);
        ErlDriverAsyncAccountingCaptureReply captured;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposing || failed, this);
            captured = RequireMetadata1170();
        }
        byte[] input = ErlDriverPrimitiveWire.Encode(new ErlDriverAsyncAccountingControlRequest(
            captured.Version,
            captured.Profile,
            captured.Epoch,
            captured.Generation,
            captured.Token,
            selected
        ));
        var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task producer = FinishCore1170Async(start.Task, input, captured);
        if (producer.IsFaulted) producer.GetAwaiter().GetResult();
        try
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposing || failed, this);
                if (busy || !appliedSuccessfully || finished || appliedAction != selected)
                    throw RuntimeAsyncAccountingCodec.Invalid();
                finished = true;
                busy = true;
                running = producer;
            }
        }
        catch
        {
            start.TrySetResult(false);
            throw;
        }
        start.TrySetResult(true);

        return producer;
    }

    private async Task FinishCore1170Async(Task<bool> start, byte[] input,
        ErlDriverAsyncAccountingCaptureReply captured)
    {
        if (!await start.ConfigureAwait(false)) return;
        try
        {
            byte[] response = await frontend.RequestAsyncAccounting1170(
                ErlDriverHostOperation.AsyncAccountingFinish1151, input).ConfigureAwait(false);
            RuntimeAsyncAccountingCodec.Ack(
                RuntimeAsyncAccountingCodec.Decode<ErlDriverAsyncAccountingAck>(response),
                captured,
                ErlDriverAsyncAccountingWireNames.Finish
            );
        }
        catch (Exception failure)
        {
            lock (gate)
            {
                failed = true;
                lastFailure = failure;
            }
            try
            {
                await Abort1170Async(failure).ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }
            throw;
        }
        finally
        {
            lock (gate) busy = false;
        }
    }

    private async Task Abort1170Async(Exception failure)
    {
        try
        {
            await frontend.AbortAsyncAccounting1170(failure).ConfigureAwait(false);
        }
        finally
        {
            lock (gate) aborted = frontend.PhysicalAsyncAccountingExit1170.IsCompletedSuccessfully;
        }
    }

    public ValueTask DisposeAsync()
    {
        bool abandonInitialization = false;
        lock (gate)
        {
            disposing = true;
            if (!initializeStarted)
            {
                initializeStarted = true;
                abandonInitialization = true;
            }
        }
        if (abandonInitialization) initializeRequested.TrySetResult(false);
        disposeRequested.TrySetResult(true);

        return new(disposal);
    }

    private async Task DisposeCore1170Async()
    {
        if (!await disposeRequested.Task.ConfigureAwait(false)) return;
        try
        {
            await initialization.ConfigureAwait(false);
        }
        catch { } // Initialization producer preserves its actual primary.
        Task? operation;
        lock (gate) operation = running;
        if (operation is not null)
        {
            try
            {
                await operation.ConfigureAwait(false);
            }
            catch { } // Its actual producer task preserves/reports the primary.
        }
        bool released = false, hadSubmission;
        ErlDriverAsyncAccountingCaptureReply? captured;
        lock (gate)
        {
            captured = metadata;
            hadSubmission = submitted;
        }
        Exception? cleanup = null;
        try
        {
            bool gone;
            lock (gate) gone = aborted;
            if (!gone && captured is not null)
            {
                byte[] input = ErlDriverPrimitiveWire.Encode(new ErlDriverAsyncAccountingReleaseRequest(
                    captured.Version,
                    captured.Profile,
                    captured.Epoch,
                    captured.Generation,
                    captured.Token
                ));
                try
                {
                    byte[] response = await frontend.RequestAsyncAccounting1170(
                        ErlDriverHostOperation.AsyncAccountingRelease1151, input).ConfigureAwait(false);
                    RuntimeAsyncAccountingCodec.Ack(
                        RuntimeAsyncAccountingCodec.Decode<ErlDriverAsyncAccountingAck>(response),
                        captured,
                        ErlDriverAsyncAccountingWireNames.Release
                    );
                    released = true;
                }
                catch (Exception failure)
                {
                    cleanup = failure;
                    try
                    {
                        await Abort1170Async(failure).ConfigureAwait(false);
                    }
                    catch (Exception abort)
                    {
                        cleanup = new AggregateException(failure, abort);
                    }
                }
            }
            else if (!gone && hadSubmission)
            {
                Exception failure;
                lock (gate) failure = lastFailure ?? RuntimeAsyncAccountingCodec.Invalid();
                try
                {
                    await Abort1170Async(failure).ConfigureAwait(false);
                }
                catch (Exception abort)
                {
                    cleanup = abort;
                }
            }
        }
        catch (Exception failure)
        {
            cleanup = failure;
            try
            {
                await Abort1170Async(failure).ConfigureAwait(false);
            }
            catch (Exception abort)
            {
                cleanup = new AggregateException(failure, abort);
            }
        }
        finally
        {
            // Unknown remote outcome must reach successful-only owned child
            // exit before dropping the real frontend/child lifetime pin.
            if (hadSubmission && !released)
                await frontend.PhysicalAsyncAccountingExit1170.ConfigureAwait(false);
            frontendLease.Dispose();
        }
        if (cleanup is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
    }
}
