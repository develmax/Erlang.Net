using System.Collections;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.OpaqueReceiverCollectionNames;

namespace Erlang.Tests;

internal static class OpaqueReceiverCollection
{
    internal static async Task Collect(OpaqueBoundaryFixture fixture)
    {
        ProcessContext actual = await fixture.Receiver!.Ready;
        object heap = actual.GetType().GetField(Heap, OpaqueBoundaryNames.Members)!.GetValue(actual)!;
        int before = OpaqueBoundaryCustody.HeaderLeases(heap, fixture.Atomics).Count;
        long guestBefore = fixture.Atomics.Count(OpaqueBoundaryNames.GuestRoots);
        object tracker = Property(actual.Mailbox, Retirements);
        var pending = new List<Task>();
        lock (tracker.GetType().GetField(Gate, OpaqueBoundaryNames.Members)!.GetValue(tracker)!)
            foreach (string list in new[] { Active, Failed })
                foreach (object work in (IEnumerable)tracker.GetType().GetField(list, OpaqueBoundaryNames.Members)!.GetValue(tracker)!)
                    pending.Add((Task)Property(Property(work, Completion), CompletionTask));
        // Await consumed work outside all gates. Closing/draining this tracker
        // here would reject the real receiver invocation used for collection.
        await Task.WhenAll(pending).WaitAsync(OpaqueBoundaryNames.Deadline);
        await fixture.Receiver.InvokeAsync(async context =>
        {
            Term result = await fixture.Runtime.Modules.Call(context, ErlangModuleNames.Module, GarbageCollect);
            OpaqueBoundaryFixture.Require(result.Equals(Term.A(ErlangBooleanAtoms.True)));

            return true;
        }).WaitAsync(OpaqueBoundaryNames.Deadline);
        int after = OpaqueBoundaryCustody.HeaderLeases(heap, fixture.Atomics).Count;
        long guestAfter = fixture.Atomics.Count(OpaqueBoundaryNames.GuestRoots);
        Console.WriteLine(
            Diagnostic,
            before,
            after,
            guestBefore,
            guestAfter
        );
        OpaqueBoundaryFixture.Require(after == 0 && guestAfter == 0);
    }
}
