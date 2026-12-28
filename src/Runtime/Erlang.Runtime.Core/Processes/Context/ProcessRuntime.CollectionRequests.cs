namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal void AdmitSignals(ProcessContext owner)
    {
        try
        {
            AdmitSignalsCore(owner);
        }
        finally
        {
            try
            {
                DrainCollectionRequests(owner);
            }
            finally
            {
                DrainMessageQueuePoliciesSynchronously(owner);
            }
        }
    }

    private void ClaimCollectionRequest(ProcessContext target, ProcessGarbageCollectionRequest request)
    {
        lock (gate)
        {
            if (request.State != ProcessCollectionRequestState.Pending || target.Terminated
                || !target.PendingGarbageCollections.Contains(request))
                return;
            request.State = ProcessCollectionRequestState.Ready;
            target.ReadyGarbageCollections.AddLast(request.QueueNode);
        }
    }

    private void DrainCollectionRequests(ProcessContext target)
    {
        // AdmitSignals can also be called by locked Host readers and dirty
        // signal handlers. Those may claim metadata, never collect guest roots.
        if (!RuntimeActorExecutionTurn.IsOwnedBy(target) || System.Threading.Monitor.IsEntered(gate)
            || target.Mailbox.DeferredGateHeld)
            return;
        lock (gate)
        {
            if (target.DrainingGarbageCollections || target.Terminated || IsHaltRequested)
                return;
            target.DrainingGarbageCollections = true;
        }
        try
        {
            while (true)
            {
                ProcessGarbageCollectionRequest request;
                lock (gate)
                {
                    if (target.Terminated || IsHaltRequested || target.ReadyGarbageCollections.First is not { } node)
                        return;
                    target.ReadyGarbageCollections.RemoveFirst();
                    request = node.Value;
                    if (request.State != ProcessCollectionRequestState.Ready)
                        continue;
                    request.State = ProcessCollectionRequestState.Running;
                }
                try
                {
                    // OTP 29.2.1 execute_sys_tasks acknowledges GC requests
                    // for an already hibernated process without a new sweep.
                    // The saved continuation and the compact arena stay intact.
                    if (!target.WaitingForHibernateTransfer && !target.WaitingForHibernateInstruction)
                        CollectAtProcessSafePoint(target, request.Major);
                }
                catch (Exception collectionFailure)
                {
                    try
                    {
                        CompleteCollectionRequest(request, false, true);
                    }
                    catch (Exception replyFailure)
                    {
                        throw new AggregateException(collectionFailure, replyFailure);
                    }
                    throw;
                }
                CompleteCollectionRequest(request, true, true);
            }
        }
        finally
        {
            lock (gate)
                target.DrainingGarbageCollections = false;
        }
    }

    internal bool CollectOnHeapPressure { get; init; }

    internal void FinishBifAllocation(ProcessContext context, (long Limit, long Epoch, long LastBlock) before, bool light)
    {
        if (before.Limit == 0 || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || context.Mailbox.DeferredGateHeld || System.Threading.Monitor.IsEntered(gate))
            return;
        // The x64 light BIF fragment is still on the native Erlang stack.
        // Its aligned return address survives the check and any collection,
        // then disappears before the caller handles a result or exception.
        if (!context.TermHeap506.OverflowedBifAllocation(before, context.StackWords(light ? 1 : 0))) return;
        if (light) context.PushBeamContinuation();
        try
        {
            CollectWithFragmentRoots(
                context,
                false,
                0,
                true,
                false,
                false,
                light ? before.LastBlock : long.MaxValue
            );
        }
        finally
        {
            if (light) context.PopBeamContinuation();
        }
    }

    // erl_process.c scheduler_gc_proc tests ERTS_IS_GC_DESIRED in words.
    // Recheck after a suspended receive has installed its selected registers.
    internal void CheckResumedFragments(ProcessContext context)
    {
        if (!context.VmStorageBackingEnabled || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || context.Mailbox.DeferredGateHeld || System.Threading.Monitor.IsEntered(gate))
            return;
        var heap = context.TermHeap506;
        if (heap.BifFragmentCapacity > 0 && heap.FragmentPressure(context.StackWords(0)))
            CollectAtProcessSafePoint(context, false);
    }

    internal void CheckBinaryHeap(ProcessContext context)
    {
        if (context.BinaryCollectionPending && context.VmStorageBackingEnabled
            && RuntimeActorExecutionTurn.IsOwnedBy(context) && !context.Mailbox.DeferredGateHeld
            && !System.Threading.Monitor.IsEntered(gate))
            CollectAtProcessSafePoint(context, false);
    }

    internal void CheckDictionaryHeap(ProcessContext context, int requestedWords)
    {
        if (requestedWords == 0 || !context.VmStorageBackingEnabled || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || context.Mailbox.DeferredGateHeld || System.Threading.Monitor.IsEntered(gate))
            return;
        long extra = context.StackWords(0) + ProcessMemoryLayout.ReservedHeapWords;
        if (context.TermHeap506.YoungFreeWords < requestedWords + extra)
        {
            // HeapWordsLeft uses S_REDZONE. The JIT has also pushed the
            // BIF return address. Count it during the collection itself.
            using var call = context.EnterManagedFrame(0);
            CollectAtProcessSafePoint(context, false, (ulong)requestedWords);
        }
    }

    internal void CheckBeamHeap(ProcessContext context, ulong requestedWords, bool implicitContinuation = true)
    {
        // In the native stack layout a bare callee already has its return
        // address. Once allocate executes, the saved Y frame accounts for it.
        ulong checkWords = requestedWords + (implicitContinuation ? 1UL : 0UL);
        // Only after applying the instruction's Live operand. The ordinary
        // process collector owns all register, stack, message and native roots.
        if (context.MaximumHeap.Size != 0)
        {
            if (context.VmStorageBackingEnabled && RuntimeActorExecutionTurn.IsOwnedBy(context) &&
                !context.Mailbox.DeferredGateHeld && !System.Threading.Monitor.IsEntered(gate) &&
                context.NeedsBeamCollection(checkWords + (ulong)context.StackWords(0) + ProcessMemoryLayout.ReservedHeapWords))
            {
                CollectInstructionHeap(context, requestedWords, implicitContinuation);

                return;
            }
            CheckMaximumHeap(context);
        }
        else if (context.VmStorageBackingEnabled && RuntimeActorExecutionTurn.IsOwnedBy(context)
            && !context.Mailbox.DeferredGateHeld && !System.Threading.Monitor.IsEntered(gate))
        {
            var heap = context.TermHeap506;
            heap.EnsureInitialCapacity();
            // Native Y reservations are already charged to the young arena.
            ulong needed = checkWords + (ulong)context.StackWords(0) + ProcessMemoryLayout.ReservedHeapWords;
            if (needed > (ulong)heap.YoungFreeWords)
            {
                CollectInstructionHeap(context, requestedWords, implicitContinuation);

                return;
            }
        }
        if (context.BinaryCollectionPending)
        {
            CheckBinaryHeap(context);

            return;
        }
        bool sharedLimit = context.MaximumHeap is { Size: > 0, Shared: true };
        if ((CollectOnHeapPressure || sharedLimit) && context.VmStorageBackingEnabled
            && (context.TermHeap506.NurseryFull || (sharedLimit &&
                context.TermHeap506.BinaryPressureWords >= context.MaximumHeap.Size))
            && RuntimeActorExecutionTurn.IsOwnedBy(context) && !context.Mailbox.DeferredGateHeld
            && !System.Threading.Monitor.IsEntered(gate))
        {
            CollectAtProcessSafePoint(context, true);
        }
    }

    private void CollectInstructionHeap(ProcessContext context, ulong requestedWords, bool implicitContinuation)
    {
        // The call to the JIT collection fragment also pushes its own return
        // address. Only the requested allocation goes into the need argument.
        using var call = context.EnterManagedFrame(implicitContinuation ? 1 : 0);
        CollectAtProcessSafePoint(context, false, requestedWords);
    }

    internal async ValueTask CollectManagedPressure(ProcessContext context, bool major = false, long? copyWords = null)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context) || context.Mailbox.DeferredGateHeld
            || System.Threading.Monitor.IsEntered(gate))
            return;

        CollectAtProcessSafePoint(context, major, chargeBeam: false);
        var live = context.TermHeap506.AllocationSnapshot567;
        // A managed continuation may know the guest roots at an OTP copy
        // boundary. This affects reductions only. Heap limits use the real sweep.
        long words = copyWords ?? (live.NurseryAllocationWords + live.SurvivorAllocationWords + live.OldAllocationWords);
        await context.ChargeAsync((int)Math.Clamp(words / 10, 1, int.MaxValue));
    }

    private void CollectAtProcessSafePoint(
        ProcessContext target,
        bool major,
        ulong requestedWords = 0,
        bool chargeBeam = true,
        bool hibernate = false,
        bool keepFrames = false
    )
        => CollectWithFragmentRoots(
            target,
            major,
            requestedWords,
            chargeBeam,
            hibernate,
            keepFrames,
            long.MaxValue
        );

    private void CollectWithFragmentRoots(
        ProcessContext target,
        bool major,
        ulong requestedWords,
        bool chargeBeam,
        bool hibernate,
        bool keepFrames,
        long liveFragmentsAfter
    )
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(target) || System.Threading.Monitor.IsEntered(gate)
            || target.Mailbox.DeferredGateHeld)
            throw new InvalidOperationException(RuntimeActorControlNames.Foreign);
        target.Cancellation.ThrowIfCancellationRequested();
        ThrowIfHalted();
        var plan = target.PlanCollection(major, requestedWords);
        // Notices describe the roots before the sweep, including a failed
        // minor attempt. Shared binary charges still require a committed sweep.
        var limit = target.MaximumHeap;
        // A hibernation sweep does not request an ordinary minimum-size
        // destination. Keep both actual source and committed heap limits.
        // Materialize checks the temporary physical copy peak independently.
        ulong collectionPeak = hibernate && limit.Size != 0
            ? (ulong)target.PhysicalMemory().Total : plan.Peak;
        Term? beforeSweep = limit is { Size: > 0, Log: true } &&
            (limit.Shared == true || collectionPeak > limit.Size || plan.MinorAttempt > limit.Size ||
                (ulong)target.PhysicalMemory().Total > limit.Size)
            ? target.CollectionDetails(plan.HeapBlocks, plan.OldBlocks, requestedWords != 0).Details : null;
        Term? beforeMinor = beforeSweep is not null && plan.MinorAttempt != 0 && plan.AttemptBlocks != plan.HeapBlocks
            ? target.CollectionDetails(plan.AttemptBlocks, plan.OldBlocks, requestedWords != 0).Details : beforeSweep;
        // erl_gc.c checks the planned heap sizes before it allocates old
        // space or starts a copy. A rejected attempt must also leave the
        // physical generation and scheduler collection counters unchanged.
        if (!hibernate && limit is { Size: > 0, Kill: true } && target.VmStorageBackingEnabled)
        {
            ulong available = limit.Size;
            // On wake we can additionally prove that every charged header
            // survives the sweep. Otherwise a provisional transport header
            // may still disappear. Check its actual charge after collection.
            if (limit.Shared == true && target.TermHeap506.Hibernated)
            {
                ulong shared = target.SharedBinaryWords;
                ulong reduced = available - Math.Min(available, shared);
                if (shared != 0 && (plan.MinorAttempt > reduced || collectionPeak > reduced)
                    && target.TermHeap506.AllHibernatedBinaryChargesLive(plan.Major))
                    available = reduced;
            }
            bool rejectedMinor = plan.MinorAttempt > available;
            if (rejectedMinor || collectionPeak > available)
                CheckMaximumHeap(
                    target,
                    afterCollection: true,
                    collectionBudget: rejectedMinor ? plan.MinorAttempt : collectionPeak,
                    beforeSweep: rejectedMinor ? beforeMinor : beforeSweep
                );
        }
        bool swept = target.GarbageCollectionPolicy.CollectForArena(
            plan.Major,
            hibernate,
            selectedMajor =>
        {
            if (target.VmStorageBackingEnabled)
            {
                var result = target.CollectProcessHeap(
                    selectedMajor,
                    plan.NextOld,
                    requestedWords,
                    hibernate,
                    keepFrames,
                    liveFragmentsAfter
                );
                if (chargeBeam && target.InBeamExecution)
                    target.BumpBeamReductions(result.CollectionReductions);
                // Guest heap collection remains authoritative. Complete the
                // lifetime of the separately managed legacy interop payloads
                // only after its real register/frame roots have been swept.
                if (ReferenceResources.HasManagedCollectionPayloads)
                    CollectManagedHeap(selectedMajor);
            }
            else
                CollectManagedHeap(selectedMajor); // existing opaque Host backing only
        }
        );
        target.CommitCollectionBudget(swept ? 0 : plan.NextOld);
        if (target.MaximumHeap.Size == 0) return;
        // erl_gc.c garbage_collect_hibernate uses a dedicated contraction.
        // Only a confirmed in-place shrink can replace the previous source
        // size here. Materialize retains its source + destination guard.
        // CheckMaximumHeap charges each surviving shared header separately.
        if (hibernate && target.VmStorageBackingEnabled && target.StackWords(0) == 0 &&
            target.TermHeap506.TryCompactReadonlyHibernate())
            collectionPeak = (ulong)target.PhysicalMemory().Total;
        if (plan.MinorAttempt != 0)
            CheckMaximumHeap(
                target,
                afterCollection: true,
                collectionBudget: plan.MinorAttempt,
                beforeSweep: beforeMinor
            );
        CheckMaximumHeap(
            target,
            afterCollection: true,
            collectionBudget: collectionPeak,
            beforeSweep: beforeSweep
        );
    }

    private void CompleteCollectionRequest(ProcessGarbageCollectionRequest request, bool result, bool sendReply)
    {
        lock (gate)
        {
            if (request.State == ProcessCollectionRequestState.Completed)
                return;
            request.State = ProcessCollectionRequestState.Completed;
            if (request.Target is { } target)
                target.PendingGarbageCollections.Remove(request);
            if (request.QueueNode.List is { } queue)
                queue.Remove(request.QueueNode);
            try
            {
                if (sendReply)
                    ReplyGarbageCollection(request, result, request.Target?.Self);
            }
            finally
            {
                // Only an idempotent metadata retirement latch under R. Actual
                // graph cleanup is independently scheduled by the existing641 owner.
                request.Custody.Close641();
            }
        }
    }

    private void RetireCollectionRequests(ProcessContext target, bool sendReplies)
    {
        // Called under R by both normal termination and immediate VM halt.
        List<Exception>? failures = null;
        while (target.PendingGarbageCollections.Count != 0)
        {
            ProcessGarbageCollectionRequest? request = null;
            foreach (var pending in target.PendingGarbageCollections)
            {
                request = pending;
                break;
            }
            try
            {
                CompleteCollectionRequest(request!, false, sendReplies);
            }
            catch (Exception failure)
            {
                (failures ??= new()).Add(failure);
            }
        }
        target.ReadyGarbageCollections.Clear();
        if (failures is not null)
            throw new AggregateException(failures);
    }
}
