namespace Erlang;

public sealed partial class ProcessContext : ITermExecutionContext
{
    internal ProcessContext(
        ProcessRuntime runtime,
        Pid pid,
        Term? initialCall = null,
        ProcessResourcePolicy? heapPolicy = null
    )
    {
        Runtime = runtime;
        // ProcessDictionary opens the first term frame and captures both heap minima.
        if (heapPolicy is { } policy)
            initialHeapPolicy = policy;
        Dictionary = new(this);
        SequentialTrace = new(this);
        InitialCall = initialCall ?? ProcessInfoAtoms.Undefined;
        Self = pid;
        GroupLeader = pid;
        Mailbox = new()
        {
            Owner = pid,
            Runtime593 = runtime,
            IncomingTerm = Runtime.ObserveIncomingTerm,
            TrySendBacked = (message, priority) => Runtime.TrySendBackedRawMailbox(this, message, priority),
            HaltRequested = () => Runtime.IsHaltRequested,
            ProcessSignals = () => Runtime.AdmitSignals(this),
            ProcessStoragePolicies = () => Runtime.DrainMessageQueuePoliciesAsync(this),
            PendingSignalAdded428 = priority => Runtime.NotifyDirtySignalHandler428(this, priority),
            WaitForExecution = WaitIfSuspended,
            SuspensionTime = () => Interlocked.Read(ref cumulativeSuspensionTicks),
            ExecutionBlocked = () => SuspensionRequested,
            MessageReceived = SavedCalls.Received,
            MessageAdmitted = (message, from) => Runtime.ProcessTracing.Admitted(this, message, from),
            MessageAdmittedSnapshot = (message, from, publication) => Runtime.ProcessTracing.AdmittedSnapshot593(
                this,
                message,
                from,
                publication
            ),
            TraceReceived = (
                message,
                token,
                preserve,
                revision
            ) => Runtime.SequenceTracing.Received(
                this,
                message,
                token,
                preserve,
                revision
            ),
            ReceiveTimedOut = () =>
            {
                SavedCalls.TimedOut();
                Runtime.ProcessTracing.Admitted(this, Term.A(ProcessTraceNames.Timeout), Term.A(ProcessTraceNames.ClockService));
            },
            WaitingStateChanged = waiting => WaitingForMessage = waiting,
            QueueLengthChanged = count => Runtime.SystemMonitoring.QueueChanged(Self, count)
        };
    }

    internal volatile DistributionSignalDrain? DeferredSignalDrain;
    internal CancellationTokenSource Stop { get; } = new();
    internal TaskCompletionSource<Term> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Unwound { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal HashSet<Pid> Links { get; } = new();
    internal Dictionary<Pid, ProcessLinkIdentity> LinkIdentities { get; } = new();
    internal Dictionary<ProcessLinkIdentity, Pid> PendingLinkOrigins { get; } = new();
    internal HashSet<PortTerm> PortLinks { get; } = new();
    internal HashSet<PortTerm> PriorityPortLinks { get; } = new();
    internal HashSet<Pid> PriorityLinks { get; } = new();
    internal bool AsyncDistribution
    {
        get; set;
    }
    internal bool Terminated;
    internal volatile bool SuspensionRequested;
    internal HashSet<ProcessCodeRequest> PendingCodeChecks { get; } = new();
    internal HashSet<ProcessGarbageCollectionRequest> PendingGarbageCollections { get; } = new();
    internal HashSet<ProcessInfoRequest> PendingInfoRequests { get; } = new();
    internal HashSet<ProcessDisplayRequest> PendingDisplayRequests { get; } = new();
    internal volatile bool WaitingForMessage;
    internal volatile bool WaitingForHibernateTransfer;
    internal volatile bool ExecutionStarted;
    internal volatile bool Yielding;
    internal HashSet<ProcessSavedCallRequest> PendingSavedCallRequests { get; } = new();
    internal ProcessSavedCalls SavedCalls { get; } = new();
    internal SequenceTraceState SequentialTrace { get; }
    private int reductions;
    private long cumulativeReductions;
    internal Term InitialCall
    {
        get;
    }
    private Atom errorHandler = ProcessInfoLogicalAtoms.DefaultErrorHandler;
    internal Atom ErrorHandler
    {
        get => Volatile.Read(ref errorHandler);
        set => Volatile.Write(ref errorHandler, value);
    }
    private int schedulingPriority = (int)ProcessSchedulingPriority.Normal;
    internal RuntimeProcessTaskScheduler? ActorTaskScheduler { get; set; }
    internal int SchedulerBinding { get; set; }
    internal ProcessSchedulingPriority SchedulingPriorityLevel
    {
        get => (ProcessSchedulingPriority)Volatile.Read(ref schedulingPriority);
        set => Volatile.Write(ref schedulingPriority, (int)value);
    }
    internal Atom SchedulingPriority => ProcessPriorityValues.ToAtom(SchedulingPriorityLevel);
    internal long CumulativeReductions => Interlocked.Read(ref cumulativeReductions);
    private readonly AsyncLocal<ErlangExecutionFrame?> executionFrame = new();
    private ErlangExecutionFrame? visibleExecutionFrame;
    private readonly object codeGate = new();
    private readonly Dictionary<ModuleCodeImage, int> activeCode = new();
    private readonly AsyncLocal<SourceExecution?> sourceExecution = new();

    private sealed record SourceExecution(
        ModuleCodeImage Image,
        object Owner,
        SourceExecution? Parent,
        ModuleLiteralLease? Literals800
    );

    private sealed class SourceExecutionScope(ProcessContext context, SourceExecution current) : IDisposable
    {
        private int disposed;

        public void RestoreFlow() => context.sourceExecution.Value = current.Parent;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            RestoreFlow();
        }
    }

    private sealed class SourceCodeScope(SourceCodeLease lease, IDisposable flow) : IDisposable
    {
        public void RestoreFlow() => ((SourceExecutionScope)flow).RestoreFlow();

        public void Dispose()
        {
            flow.Dispose();
            lease.Dispose();
        }
    }

    internal SourceCodeEntry? CaptureExecutingCode()
    {
        var caller = sourceExecution.Value;

        return caller is not null && IsExecutingCode(caller.Image) ? new SourceCodeEntry(caller.Owner, caller.Image) : null;
    }

    public ModuleCodeImage? ExecutingSourceImage(object owner)
    {
        var current = sourceExecution.Value;

        return current is not null && ReferenceEquals(current.Owner, owner) ? current.Image : null;
    }

    public IDisposable EnterSourceCode(ModuleCodeImage image, object owner)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(owner);
        var lease = Runtime.Modules.ReserveSourceCode(this, image);

        IDisposable? flow800 = null;
        try
        {
            flow800 = lease.Attach(owner);

            return new SourceCodeScope(lease, flow800);
        }
        catch
        {
            try
            {
                flow800?.Dispose();
            }
            finally
            {
                lease.Dispose();
            }
            throw;
        }
    }

    internal SourceCodeLease ReserveSourceCode(ModuleCodeImage image)
    {
        ModuleLiteralDomain? domain800 = image.LiteralDomain819;
        if (domain800 is not null && !ReferenceEquals(domain800.Runtime800, Runtime))
            throw new InvalidOperationException(ModuleLiteralNames.Invalid);
        ModuleLiteralLease? literals800 = domain800?.AcquireForImage800(image);
        bool registered800 = false;
        try
        {
            lock (codeGate)
            {
                activeCode[image] = activeCode.GetValueOrDefault(image) + 1;
                registered800 = true;
            }

            return new SourceCodeLease(this, image, literals800);
        }
        catch
        {
            if (registered800) ReleaseSourceCode(image);
            literals800?.Dispose();
            throw;
        }
    }

    internal IDisposable AttachSourceCode(ModuleCodeImage image, object owner, ModuleLiteralLease? literals800 = null)
    {
        var current = new SourceExecution(
            image,
            owner,
            sourceExecution.Value,
            literals800
        );
        var scope = new SourceExecutionScope(this, current);
        sourceExecution.Value = current;

        return scope;
    }

    internal void ReleaseSourceCode(ModuleCodeImage image)
    {
        lock (codeGate)
        {
            int count = activeCode[image];
            if (count == 1)
                activeCode.Remove(image);
            else
                activeCode[image] = count - 1;
        }
    }

    internal bool IsExecutingCode(ModuleCodeImage image)
    {
        lock (codeGate)
            return activeCode.ContainsKey(image);
    }

    internal void RestoreSourceCodeFlow(IDisposable scope) => ((SourceCodeScope)scope).RestoreFlow();

    private sealed class ExecutionFrameScope(ProcessContext context, ErlangExecutionFrame? parent) : IDisposable
    {
        public void Dispose()
        {
            context.executionFrame.Value = parent;
            Volatile.Write(ref context.visibleExecutionFrame, parent);
        }
    }

    public string? CurrentFunction => executionFrame.Value?.Function;
    public int CurrentFunctionArity => executionFrame.Value?.Arity ?? 0;

    internal Term SnapshotCurrentFunction() => ProcessInfoFrames.Current(Volatile.Read(ref visibleExecutionFrame));

    internal Term SnapshotCurrentLocation()
    {
        var frame = Volatile.Read(ref visibleExecutionFrame);

        return frame is null ? ProcessInfoAtoms.Undefined : Term.Tuple(
            Term.A(frame.Module),
            Term.A(frame.Function),
            Term.I(frame.Arity),
            frame.SourceLocation ?? Nil.Value
        );
    }

    internal Term SnapshotCurrentStackTrace() => ProcessInfoFrames.Stack(Volatile.Read(ref visibleExecutionFrame), Runtime.BacktraceDepth);

    internal IReadOnlyList<ErlangExecutionFrame> SnapshotDisplayFrames()
    {
        var frames = new List<ErlangExecutionFrame>();
        ErlangExecutionFrame? frame = Volatile.Read(ref visibleExecutionFrame);
        while (frame is not null)
        {
            frames.Add(frame);
            frame = frame.Parent;
        }

        return frames;
    }

    public IDisposable EnterFunction(string module, string function, int arity)
        => EnterFrame(
            module,
            function,
            arity,
            false
        );

    internal IDisposable EnterSourceWrapper(
        string module,
        string function,
        int arity
    )
        => EnterFrame(
            module,
            function,
            arity,
            true
        );

    internal IDisposable EnterSourceWrapperBody(
        string module,
        string function,
        int arity
    )
    {
        var previous = executionFrame.Value;
        var parent = previous is { SourceWrapper: true } && previous.Module == module ? previous.Parent : previous;
        executionFrame.Value = new(
            module,
            function,
            arity,
            parent,
            true
        );
        Volatile.Write(ref visibleExecutionFrame, executionFrame.Value);

        return new ExecutionFrameScope(this, previous);
    }

    private IDisposable EnterFrame(
        string module,
        string function,
        int arity,
        bool sourceWrapper
    )
    {
        var previous = executionFrame.Value;
        executionFrame.Value = new(
            module,
            function,
            arity,
            previous,
            sourceWrapper
        );
        var selected = selectedErrorHandler.Value;
        if (!sourceWrapper && selected is not null && selected.Frame is null
            && selected.Module == module && selected.Function == function && selected.Arguments.Count == arity)
            selected.Frame = executionFrame.Value;
        Volatile.Write(ref visibleExecutionFrame, executionFrame.Value);

        return new ExecutionFrameScope(this, previous);
    }

    internal ErlangExecutionFrame? CaptureExecutionChain() => executionFrame.Value;

    internal ErlangException CaptureSourceFailure(
        ErlangException exception,
        IReadOnlyList<Term>? arguments = null
    ) => RuntimeExceptionCapture.Source(
        this,
        exception,
        executionFrame.Value,
        arguments
    );

    internal ErlangException CaptureCallFailure(
        ErlangException exception,
        string module,
        string function,
        IReadOnlyList<Term> arguments
    ) => CaptureUntrustedCallFailure(
        exception,
        module,
        function,
        arguments
    );

    internal ErlangException CaptureNativeFailure(
        ErlangException exception,
        string module,
        string function,
        IReadOnlyList<Term> arguments
    ) => RuntimeExceptionCapture.Call(
        this,
        exception,
        executionFrame.Value,
        module,
        function,
        arguments,
        true
    );

    internal Term CaptureErrorStack(
        Term arguments,
        MapTerm? info,
        string? builtin = null,
        Term? builtinSourceLocation = null
    )
    {
        var frames = new List<Term>();
        Term location = info is null ? Nil.Value : Term.List(Term.Tuple(Term.A(ErlangErrorMetadataNames.ErrorInfo), info));
        var frame = executionFrame.Value;
        if (builtin is not null)
            frames.Add(Term.Tuple(
                Term.A(ErlangModuleNames.Module),
                Term.A(builtin),
                arguments,
                builtinSourceLocation is null
                    ? location
                    : Cons.From(Cons.Items(builtinSourceLocation).Concat(Cons.Items(location)))
            ));
        if (builtin is not null && frame is { SourceWrapper: true }
            && frame.Module == ErlangModuleNames.Module && frame.Function == builtin
            && arguments is Cons or Nil && Cons.Items(arguments).Count() == frame.Arity)
            frame = frame.Parent;
        bool first = builtin is null;
        int depth = Math.Max(1, Runtime.BacktraceDepth);
        object? previousContinuation = null;
        while (frame is not null && frames.Count < depth)
        {
            if (frame.ContinuationIdentity is { } continuation && ReferenceEquals(continuation, previousContinuation))
            {
                frame = frame.Parent;
                continue;
            }
            previousContinuation = frame.ContinuationIdentity;
            frames.Add(Term.Tuple(
                Term.A(frame.Module),
                Term.A(frame.Function),
                first && arguments is Cons or Nil ? arguments
                    : frame.HostHandlerArguments is { } handlerArguments ? Cons.From(handlerArguments) : Term.I(frame.Arity),
                first && info is not null
                    ? Cons.From(Cons.Items(frame.SourceLocation ?? Nil.Value).Concat(Cons.Items(location)))
                    : frame.HostHandlerArguments is not null ? Nil.Value : frame.SourceLocation ?? Nil.Value
            ));
            first = false;
            frame = frame.Parent;
        }

        return Cons.From(frames);
    }

    public ProcessRuntime Runtime
    {
        get;
    }
    internal Pid? SpawnParent { get; init; }
    public Pid Self
    {
        get;
    }
    internal RuntimeDistributionRole DistributionRole
    {
        get; set;
    }
    public Mailbox Mailbox
    {
        get;
    }
    public bool TrapExits
    {
        get; set;
    }
    public Term? ExitReason
    {
        get; internal set;
    }
    public CancellationToken Cancellation => Stop.Token;
    public ProcessDictionary Dictionary { get; }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    public void Halt(int status) => Runtime.Halt(this, status);

    public ValueTask ReduceAsync() => ChargeAsync(1);

    internal void BumpBeamReductions(int cost)
    {
        // No suspension between the committed move and heap budget check.
        int charge = Math.Min(cost, Math.Max(0, ProcessSchedulingLimits.CooperativeSlice - reductions));
        if (charge == 0) return;
        Interlocked.Add(ref cumulativeReductions, charge);
        ChargeScheduledReductions(charge);
        reductions += charge;
    }

    // A light BIF that yields on the decrement restarts at its entry.
    internal ValueTask BeamLightCall()
        => reductions >= ProcessSchedulingLimits.CooperativeSlice - 1 ? RetryLightCall() : ReduceAsync();

    private async ValueTask RetryLightCall()
    {
        await ReduceAsync();
        await ReduceAsync();
    }

    // A forced process-info signal is one unit of signal handling, after
    // taking the snapshot. Never reschedule under the admission lock.
    internal void ChargeProcessInfoSignal()
    {
        if (guestStack is null) return;
        Interlocked.Increment(ref cumulativeReductions);
        ChargeScheduledReductions(1);
    }

    public ProcessExecutionAwaitable ExecutionCheckpoint() => new(
        ChargeAsync(1), ActorTaskScheduler, ProcessExecutionAdmission.Continuation);

    internal ProcessExecutionAwaitable BeamCheckpoint(int cost) => new(
        ChargeAsync(cost), ActorTaskScheduler, ProcessExecutionAdmission.Continuation);

    public ProcessExecutionAwaitable YieldExecution() => new(
        ValueTask.CompletedTask, ActorTaskScheduler, ProcessExecutionAdmission.StackUnwind);

    private ProcessExecutionAwaitable YieldReduction() => new(
        ValueTask.CompletedTask, ActorTaskScheduler, ProcessExecutionAdmission.Reduction);

    private enum ReductionCharge
    {
        Ordinary,
        Cooperative,
        BifReturn
    }

    internal ValueTask ChargeAsync(int count) => ChargeAsync(count, ReductionCharge.Ordinary);

    // A multi-slice native traversal has no BEAM return edge between
    // chunks. It must hand back control when the current slice expires.
    internal ValueTask BumpReductionsAsync(int count) => ChargeAsync(count, ReductionCharge.Cooperative);

    internal ValueTask BumpBifReductionsAsync(int count) => ChargeAsync(count, ReductionCharge.BifReturn);

    private ValueTask ChargeAsync(int count, ReductionCharge mode)
    {
        try
        {
            Runtime.ThrowIfHalted();
            Cancellation.ThrowIfCancellationRequested();
            if (MaximumHeap.Size != 0) Runtime.CheckMaximumHeap(this);
            if (Mailbox.HasMessageQueuePolicyWork)
                return ChargeAfterStoragePolicies(count, mode);
            if (SuspensionRequested)
                return ChargeAfterSuspension156(count, mode);

            return ChargeReady156(count, mode);
        }
        catch (Exception failure)
        {
            // Preserve async ValueTask exception/cancellation completion rather
            // than turning the public checkpoint into a synchronous throw.
            var completion = System.Runtime.CompilerServices.AsyncValueTaskMethodBuilder.Create();
            completion.SetException(failure);

            return completion.Task;
        }
    }

    private async ValueTask ChargeAfterStoragePolicies(int count, ReductionCharge mode)
    {
        Runtime.AdmitSignals(this);
        await Runtime.DrainMessageQueuePoliciesAsync(this);
        Runtime.ThrowIfHalted();
        Cancellation.ThrowIfCancellationRequested();
        if (SuspensionRequested)
            await WaitIfSuspended();
        await ChargeReady156(count, mode);
    }

    private async ValueTask ChargeAfterSuspension156(int count, ReductionCharge mode)
    {
        await WaitIfSuspended();
        await ChargeReady156(count, mode);
    }

    private ValueTask ChargeReady156(int count, ReductionCharge mode)
    {
        if (count == 0) return ValueTask.CompletedTask;
        if (mode != ReductionCharge.Ordinary)
            count = Math.Min(count, Math.Max(0, ProcessSchedulingLimits.CooperativeSlice - reductions));
        if (count == 0)
            return mode == ReductionCharge.Cooperative ? YieldCharged156() : ValueTask.CompletedTask;
        Interlocked.Add(ref cumulativeReductions, count);
        ChargeScheduledReductions(count);
        reductions += count;
        // BUMP_REDS saturates FCALLS. The next BEAM call/return check,
        // not the BIF body itself, hands control back to the scheduler.
        if (mode == ReductionCharge.BifReturn && InBeamExecution) return ValueTask.CompletedTask;
        if (reductions >= ProcessSchedulingLimits.CooperativeSlice)
            return YieldCharged156();

        return ValueTask.CompletedTask;
    }

    private async ValueTask YieldCharged156()
    {
        reductions = 0;
        Runtime.AdmitSignals(this);
        if (InBeamExecution) Mailbox.FlushBeamSelfSignals();
        Yielding = true;
        try
        {
            await YieldReduction();
        }
        finally
        {
            Yielding = false;
        }
        Runtime.ThrowIfHalted();
        Cancellation.ThrowIfCancellationRequested();
    }

    internal async ValueTask<long> WaitIfSuspended()
    {
        if (!SuspensionRequested)
            return 0;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (SuspensionRequested)
        {
            Runtime.ThrowIfHalted();
            Cancellation.ThrowIfCancellationRequested();
            Runtime.AdmitSignals(this);
            Task? resumed = Runtime.Suspensions.EnterPause(this);
            if (resumed is null)
                break;
            await Mailbox.WaitForControlCompletion(resumed, Cancellation);
        }

        long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
        Interlocked.Add(ref cumulativeSuspensionTicks, elapsed);

        return elapsed;
    }

    public ValueTask<T?> ReceiveAsync<T>(Func<Term, T?> select, TimeSpan? timeout = null) where T : class
        => ReceiveWithCancellation(select, timeout, Cancellation);

    internal ValueTask<T?> ReceiveErlangAsync<T>(Func<Term, T?> select, Term timeout) where T : class
        => ReceiveWithCancellation(
            select,
            null,
            Cancellation,
            timeout
        );

    internal async ValueTask<T?> ReceiveForOperationAsync<T>(
        Func<Term, T?> select,
        CancellationToken operationCancellation
    ) where T : class
    {
        if (!operationCancellation.CanBeCanceled || operationCancellation == Cancellation)
            return await ReceiveWithCancellation(select, null, Cancellation);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(Cancellation, operationCancellation);

        return await ReceiveWithCancellation(select, null, linked.Token);
    }

    private async ValueTask<T?> ReceiveWithCancellation<T>(
        Func<Term, T?> select,
        TimeSpan? timeout,
        CancellationToken cancellation,
        Term? erlangTimeout = null
    ) where T : class
    {
        Runtime.ThrowIfHalted();
        try
        {
            T? result = erlangTimeout is null
                ? await Mailbox.ReceiveAsync(select, timeout, cancellation)
                : await Mailbox.ReceiveErlangAsync(select, erlangTimeout, cancellation);
            try
            {
                Runtime.ThrowIfHalted();

                return result;
            }
            catch
            {
                if (result is IGuestMailboxSelection abandonedSelection)
                    abandonedSelection.Dispose();
                throw;
            }
        }
        catch (OperationCanceledException) when (Runtime.IsHaltRequested)
        {
            throw new ProcessHaltTransfer(Runtime);
        }
    }

    public void Exit(Term reason) => throw new ErlangException(reason, ErlangExceptionClasses.Exit);
}
