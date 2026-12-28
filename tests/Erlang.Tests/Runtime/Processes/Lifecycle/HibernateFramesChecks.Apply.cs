using static Erlang.Term;
using static Erlang.Tests.HibernateFramesNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;
using Instruction = Erlang.Tests.InPlaceHibernateNames;

namespace Erlang.Tests;

internal static partial class HibernateFramesChecks
{
    internal static async Task ResumeApply()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var (minimum, expected) in new[] { (233, 233), (377, 610), (987, 987), (15000, 17731) })
        {
            await actor.InvokeAsync(async parent =>
            {
                var handle = (TupleTerm)await runtime.Modules.Call(
                    parent,
                    Module,
                    ResumeApplyNames.Start,
                    I(minimum)
                );
                var pid = (Pid)handle.Items[0];
                Equal(A(Arena.Ready), await Receive(parent));
                var child = Child(runtime, pid);
                await Until(() => (bool)Field(child, ResumeApplyNames.Transfer)! && (bool)Field(child, Instruction.Waiting)!);

                var fields = await Bif(
                    parent,
                    Guard.ProcessInfo,
                    pid,
                    List(
                        A(Hibernation.Status),
                        A(Hibernation.Current),
                        A(Arena.StackSize),
                        A(Arena.HeapSize),
                        A(Arena.Total),
                        A(Arena.Collection),
                        A(Budget.Minimum)
                    )
                );
                Equal(A(Guard.Waiting), Item(fields, Hibernation.Status));
                Equal(Tuple(A(Guard.ErlangModule), A(Guard.Hibernate), I(3)), Item(fields, Hibernation.Current));
                Equal(I(1), Item(fields, Arena.StackSize));
                Equal(I(expected), Item(fields, Budget.Minimum));
                // The unchanged OTP hibernate_SUITE:min_heap_size/1 checks
                // the pre-wake bound and the minimum after the first allocate.
                int compact = (int)((Integer)Item(fields, Arena.HeapSize)).Value;
                Require(compact <= 20);
                // Six cons words, the exit frame and four reserved words.
                // The empty lambda is stored once in the sealed image.
                Equal(I(11), I(compact));
                Equal(I(6), Item(Item(fields, Arena.Collection), Arena.HeapSize));
                Equal(I(compact), Item(fields, Arena.Total));
                var heap = Property(child, Collector.Heap);

                long Completed() => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);
                long before = Completed();
                lock (Property(heap, Collector.HeapGate))
                    Equal(I(compact), I((int)Property(Buffer(heap), Budget.Length)));
                runtime.Send(pid, A(Arena.Wake));
                Equal(Tuple(A(Arena.HeapSize), I(expected)), await Receive(parent));
                Equal(Tuple(
                    A(ProcLibStartupWaitHostNames.Down),
                    handle.Items[1],
                    A(Guard.Process),
                    pid,
                    A(Guard.Normal)
                ),
                    await Receive(parent));
                Require(Completed() > before);
                await Until(() => (long)Property(heap, Arena.Capacity) == 0);

                return true;
            });
        }
    }
}
