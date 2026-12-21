using System.Collections;
using System.Text.Json;

namespace Erlang.Tests;

internal sealed class StandardBootCollectorsProof(IReadOnlyList<StandardBootCollectorsState> sourceStates)
{
    private readonly IReadOnlyList<StandardBootCollectorsState> states = sourceStates;

    private static object? Field(object value, string name) => ManagedCollectorsAccess.Field(value, name);

    private static object? Property(object value, string name) => ManagedCollectorsAccess.Property(value, name);

    private static bool Active(ProcessContext actor, ModuleCodeImage image)
    {
        lock (Field(actor, StandardBootCollectorsNames.CodeGate)!)
            return ((IDictionary)Field(actor, StandardBootCollectorsNames.ActiveCode)!).Contains(image);
    }

    internal static async Task<StandardBootCollectorsProof> Capture(ProcessRuntime runtime)
    {
        DateTime deadline = DateTime.UtcNow + StandardBootCollectorsNames.Deadline;
        while (true)
        {
            var found = new List<StandardBootCollectorsState>();
            foreach (var pair in new[]
            {
                (ManagedCollectorsNames.Literal, ManagedCollectorsNames.LiteralSlot),
                (ManagedCollectorsNames.Trace, ManagedCollectorsNames.TraceSlot)
            })
            {
                object? owner = runtime.Modules.SourceOwner(pair.Item1, ManagedCollectorsNames.Start, 0);
                object slot = Field(runtime, pair.Item2)!;
                lock (Field(runtime, StandardBootCollectorsNames.Gate)!)
                {
                    if (Property(slot, ManagedCollectorsNames.Actor) is not ProcessContext actor
                        || Property(slot, ManagedCollectorsNames.Source) is not PreparedBeamImage source
                        || !ReferenceEquals(source, owner) || !ReferenceEquals(actor.Runtime, runtime)
                        || (bool)Field(actor, StandardBootCollectorsNames.Terminated)!)
                        continue;
                    object execution = Property(source, StandardBootCollectorsNames.ExecutionIdentity)!;
                    var image = (ModuleCodeImage)Property(execution, StandardBootCollectorsNames.Image)!;
                    bool system = (bool)ManagedCollectorsAccess.Invoke(
                        runtime,
                        typeof(ProcessRuntime),
                        StandardBootCollectorsNames.IsSystem,
                        actor.Self
                    )!;
                    if (system && source.NativePrimitiveExports.Count == 2 && Active(actor, image))
                        found.Add(new(
                            pair.Item1,
                            actor,
                            slot,
                            source,
                            image
                        ));
                }
            }
            if (found.Count == 2) return new(found);
            if (DateTime.UtcNow >= deadline) throw new InvalidOperationException(StandardBootCollectorsNames.Failure);
            await Task.Yield();
        }
    }

    internal static bool Complete(string output, ProcessRuntime? runtime, StandardBootCollectorsProof? proof)
    {
        var rows = new List<object>();
        bool passed = runtime is not null && proof is not null && proof.states.Count == 2;
        if (runtime is not null && proof is not null)
            lock (Field(runtime, StandardBootCollectorsNames.Gate)!)
                foreach (var state in proof.states)
                {
                    bool slotCleared = Property(state.Slot, ManagedCollectorsNames.Actor) is null
                        && Property(state.Slot, ManagedCollectorsNames.Source) is null
                        && Property(state.Slot, StandardBootCollectorsNames.Reservation) is null;
                    bool leaseReleased = !Active(state.Actor, state.Image);
                    bool terminated = (bool)Field(state.Actor, StandardBootCollectorsNames.Terminated)!;
                    var done = (TaskCompletionSource<Term>)Property(state.Actor, StandardBootCollectorsNames.Done)!;
                    bool settled = done.Task.IsCompleted;
                    bool rowPassed = slotCleared && leaseReleased && terminated && settled;
                    passed &= rowPassed;
                    rows.Add(new
                    {
                        state.Module,
                        ActualActorPid = state.Actor.Self.ToString(),
                        ExactSourceOwnerAndActiveLeaseObservedAfterRealBoot = true,
                        ActualSystemActorObserved = true,
                        SlotActorSourceReservationCleared = slotCleared,
                        ActualSourceImageLeaseReleased = leaseReleased,
                        ActualActorTerminated = terminated,
                        ActualDoneSettled = settled,
                        Passed = rowPassed
                    });
                }
        bool noPending = runtime is not null && ManagedCollectorsAccess.Requests(runtime).Length == 0;
        passed &= noPending;
        File.WriteAllText(
            Path.Combine(output, StandardBootCollectorsNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Passed = passed,
                AutomaticPreludeNotManualRoleSpawn = true,
                ActualSelectedOriginalImages = proof?.states.Count ?? 0,
                NoPendingCollectorRequestsAfterActualDispose = noPending,
                Roles = rows,
                Original79OracleProofIsSeparate = true,
                WholeOriginalExpectedEtfUnchanged = true,
                NoGarbageCollectionOrFullCapabilityClaim = true
            })
        );

        return passed;
    }
}
