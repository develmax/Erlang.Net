using System.Diagnostics;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.ResourceBinaryTestNames;
using static Erlang.Tests.BinaryMoveNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;

namespace Erlang.Tests;

internal static partial class BinaryMoveChecks
{
    // Hold a real prepared recipient frame across process-table removal.
    // This deterministic split exercises the same uncommitted owner and
    // settlement used after a lost direct-mailbox publication race.
    internal static async Task HibernateMail()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var placement in new[] { OnHeap, OffHeap })
        {
            await using var target = new RuntimeNodeFoundationHostActor(runtime);
            var recipient = await target.Ready.WaitAsync(Deadline);
            await target.InvokeAsync(child => runtime.Modules.Call(
                child,
                Module,
                ProcLibGuardNames.ProcessFlag,
                Term.A(PlacementFlag),
                Term.A(placement)
            ).AsTask());
            await actor.InvokeAsync(async context =>
            {
                var bytes = Enumerable.Range(0, 512).Select(i => (byte)i).ToArray();
                var heap = Property(context, Heap);
                using var roots = (IDisposable)Call(heap, Enter)!;
                var source = Root(roots, new BitString(bytes));
                Check(HibernateSweep(heap));
                var saved = Call(heap, Budget.Begin, true)!;
                Call(heap, Budget.End, saved);
                var sourceOwner = Property(Lookup(heap, source.Value), Backing);
                var sourceRetirement = (Task)Property(sourceOwner, Retirement);
                var pointer = Read(heap, source.Value).Data;

                long CountReferences() => (long)Property(Call(sourceOwner, BinaryInfo, pointer)!, References);
                long baseline = CountReferences();
                object registration = Call(
                    Property(runtime, MailboxRoots),
                    PrepareMessage,
                    runtime,
                    recipient,
                    Property(Property(recipient, BinaryMoveNames.Mailbox), Placement),
                    source.Value,
                    null,
                    null
                )!;
                var prepare = (Task)Call(registration, AsTask)!;
                await prepare.WaitAsync(Deadline);
                object message = Property(prepare, Result);
                Task close;
                BitString staged;
                object graph;
                await using ((IAsyncDisposable)message)
                {
                    graph = Property(message, Graph);
                    staged = (BitString)Property(message, Budget.Value);
                    var destination = Property(Property(staged, Storage), Owner);
                    var owner = Property(Lookup(destination, staged), Backing);
                    // The preparation root and its independent recipient
                    // BinRef both retain the same ordinary backing.
                    Check(ReferenceEquals(owner, sourceOwner) && CountReferences() == baseline + 2);
                    Check(!sourceRetirement.IsCompleted && staged.ToArray().SequenceEqual(bytes));
                    close = target.DisposeAsync().AsTask();
                    var elapsed = Stopwatch.StartNew();
                    while (runtime.IsAlive(recipient.Self))
                    {
                        if (elapsed.Elapsed > Deadline) throw new TimeoutException(BinaryMoveNames.Failure);
                        await Task.Delay(1);
                    }
                    Check((bool)Property(graph, GraphOwned) && !sourceRetirement.IsCompleted);
                    Check(CountReferences() == baseline + 2);
                    Check(staged.ToArray().SequenceEqual(bytes));
                    runtime.Send(recipient.Self, source.Value);
                }
                await close.WaitAsync(Deadline);
                Check(CountReferences() == baseline);
                Check(!(bool)Property(graph, GraphOwned));
                ExpectRetired(staged);
                Check(!sourceRetirement.IsCompleted && source.Value.ToArray().SequenceEqual(bytes));
                Call(roots, Clear, source.Slot);
                await Sweep(context);
                await sourceRetirement.WaitAsync(Deadline);
                ExpectRetired(source.Value);

                return true;
            });
        }
    }
}
