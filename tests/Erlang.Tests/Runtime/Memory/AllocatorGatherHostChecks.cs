using System.Numerics;
using Erlang;
namespace Erlang.Tests;

internal static class AllocatorGatherHostChecks
{
    internal static async Task NifSpans()
    {
        await using var runtime = await AllocatorGatherHostAccess.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object domain = AllocatorGatherHostAccess.Get(runtime, "NativeAllocationDomain");
        object owner = Activator.CreateInstance(typeof(ProcessRuntime).Assembly.GetType(AllocatorGatherHostNames.Nif)!, true)!;
        AllocatorGatherHostAccess.Call(owner, "JoinDomain", domain);
        AllocatorGatherHostAccess.Call(owner, "RegisterWindow434", AllocatorGatherHostNames.NifModule);
        try
        {
            nint zero = (nint)AllocatorGatherHostAccess.Call(owner, "Allocate", (nuint)0)!;
            nint small = (nint)AllocatorGatherHostAccess.Call(owner, "Allocate", (nuint)8)!;
            nint large = (nint)AllocatorGatherHostAccess.Call(owner, "Allocate", (nuint)64)!;
            AllocatorGatherHostAccess.Require(zero != 0 && small != 0 && large != 0);
            TupleTerm hist = (TupleTerm)await AllocatorGatherHostAccess.Query(actor, runtime, AllocatorGatherHostNames.Driver);
            var rows = Cons.Items(hist.Items[2]).Cast<TupleTerm>().ToArray();
            AllocatorGatherHostAccess.Require(rows.Length == 1 && rows[0].Items[0].Equals(Term.A(AllocatorGatherHostNames.NifModule))
             && rows[0].Items[1].Equals(Term.A("nif_internal")) && rows[0].Items[2].Equals(Term.Tuple(
                 Term.I(1),
                 Term.I(1),
                 Term.I(0),
                 Term.I(0),
                 Term.I(1)
             )));
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.Driver,
                true
            )).SequenceEqual(new ulong[] { 1, 8, 64 }));
            small = (nint)AllocatorGatherHostAccess.Call(
                owner,
                "Reallocate",
                small,
                (nuint)32
            )!;
            AllocatorGatherHostAccess.Require(small != 0);
            AllocatorGatherHostAccess.Call(owner, "Free", zero);
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.Driver,
                true
            )).SequenceEqual(new ulong[] { 32, 64 }));
        }
        finally
        {
            AllocatorGatherHostAccess.Call(owner, "ReclaimAll");
            AllocatorGatherHostAccess.Require((bool)AllocatorGatherHostAccess.Call(owner, "TryEndDomainMembership")!);
        }
        AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.Driver,
            true
        )).Length == 0);
    }

    internal static async Task ArrayAndPersistent()
    {
        await using var runtime = await AllocatorGatherHostAccess.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object owner = AllocatorGatherHostAccess.Get(runtime, "AtomicsOwner413");
        object array;
        using ((IDisposable)AllocatorGatherHostAccess.Call(owner, "Enter")!) array = AllocatorGatherHostAccess.Call(
            owner,
            "Create",
            (ulong)3,
            true
        )!;
        try
        {
            ulong bytes = (ulong)AllocatorGatherHostAccess.Get(array, "AllocatedBytes");
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.Standard,
                true
            )).SequenceEqual(new[] { bytes }));
        }
        finally
        {
            AllocatorGatherHostAccess.Call(owner, "Retire", array);
        }
        AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.Standard,
            true
        )).Length == 0);
        object counterOwner = AllocatorGatherHostAccess.Get(runtime, "CountersOwner421");
        object counter;
        using ((IDisposable)AllocatorGatherHostAccess.Call(counterOwner, "Enter")!) counter = AllocatorGatherHostAccess.Call(
            counterOwner,
            "Create",
            (ulong)2,
            2
        )!;
        try
        {
            ulong bytes = (ulong)AllocatorGatherHostAccess.Get(counter, "AllocatedBytes");
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.Standard,
                true
            )).SequenceEqual(new[] { bytes }));
        }
        finally
        {
            AllocatorGatherHostAccess.Call(counterOwner, "Retire", counter);
        }
        object persistent = AllocatorGatherHostAccess.Get(runtime, "PersistentTerms");
        await actor.InvokeAsync(async context => await (ValueTask<Term>)AllocatorGatherHostAccess.Call(
            persistent,
            "Put",
            context,
            Term.A("actual_allocator_key434"),
            Term.Tuple(Term.I(1), Term.I(2)),
            false
        )!);
        ulong[] pair = AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.Literal,
            true
        ));
        ulong[] table = AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.LongLived,
            true
        ));
        MapTerm info = await actor.InvokeAsync(context => Task.FromResult((MapTerm)AllocatorGatherHostAccess.Call(persistent, "Info", context)!));
        AllocatorGatherHostAccess.Require(pair.Length > 0 && table.Length > 0 && info.TryGet(Term.A("memory"), out Term? memory)
         && ((Integer)memory!).Value == pair.Concat(table).Aggregate(BigInteger.Zero, (sum, value) => sum + value));
        object arena = AllocatorGatherHostAccess.Get(persistent, "arena");
        using ((IDisposable)AllocatorGatherHostAccess.Call(arena, "AcquireSnapshot")!)
        {
            _ = await actor.InvokeAsync(async context => await (ValueTask<Term>)AllocatorGatherHostAccess.Call(
                persistent,
                "Erase",
                context,
                Term.A("actual_allocator_key434")
            )!);
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.Literal,
                true
            )).SequenceEqual(pair));
            AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
                actor,
                runtime,
                AllocatorGatherHostNames.LongLived,
                true
            )).Length == table.Length + 1);
        }
        AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.Literal,
            true
        )).Length == 0);
        AllocatorGatherHostAccess.Require(AllocatorGatherHostAccess.Extents(await AllocatorGatherHostAccess.Query(
            actor,
            runtime,
            AllocatorGatherHostNames.LongLived,
            true
        )).Length == table.Length);
    }

    internal static async Task PhysicalRetirement()
    {
        await using var runtime = await AllocatorGatherHostAccess.Create();
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext a = await first.Ready, b = await second.Ready;
        int participants = (int)AllocatorGatherHostAccess.Call(runtime, "AuxiliaryParticipants430", a)!;
        AllocatorGatherHostAccess.Require(participants == 2);
        Term valid = await first.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            AllocatorGatherHostNames.Module,
            AllocatorGatherHostNames.Hist,
            Term.Tuple(
                Term.A(AllocatorGatherHostNames.Standard),
                Term.I(participants - 1),
                Term.I(5),
                Term.I(8),
                Term.I(0),
                runtime.MakeReference()
            )
        ));
        AllocatorGatherHostAccess.Require(valid.Equals(Term.I(0)));
        try
        {
            _ = await first.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                AllocatorGatherHostNames.Module,
                AllocatorGatherHostNames.Hist,
                Term.Tuple(
                    Term.A(AllocatorGatherHostNames.Standard),
                    Term.I(participants),
                    Term.I(5),
                    Term.I(8),
                    Term.I(0),
                    runtime.MakeReference()
                )
            ));
            throw new InvalidOperationException(AllocatorGatherHostNames.Failure);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A("badarg"))) { }

        object dispatcher = AllocatorGatherHostAccess.Get(runtime, "actorDispatcher");
        // Unbound actors can migrate. Bind the actual caller before holding the
        // other lane so this control does not depend on incidental scheduling.
        await first.InvokeAsync(async context =>
        {
            _ = await runtime.Modules.Call(
                context,
                AllocatorGatherHostNames.Runtime,
                AllocatorGatherHostNames.ProcessFlag,
                Term.A(AllocatorGatherHostNames.Scheduler),
                Term.I(AllocatorGatherHostNames.CallerLane)
            );
            await Task.Yield();

            return true;
        });
        RuntimeNodeFoundationHostActor target = first;
        AllocatorGatherHostAccess.Require((int)AllocatorGatherHostAccess.Call(dispatcher, "AssignedLane420", await target.Ready)! == AllocatorGatherHostNames.CallerLane);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        object batch = AllocatorGatherHostAccess.Call(
            dispatcher,
            "PrepareAuxiliary420",
            (Action<int>)(lane =>
      {
          if (lane == AllocatorGatherHostNames.HeldLane)
          {
              entered.Set();
              release.Wait();
          }
      })
        )!;
        AllocatorGatherHostAccess.Call(batch, "Publish");
        try
        {
            AllocatorGatherHostAccess.Require(entered.Wait(AllocatorGatherHostNames.Deadline));
            Term count = await target.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                AllocatorGatherHostNames.Module,
                AllocatorGatherHostNames.Hist,
                Term.Tuple(
                    Term.A(AllocatorGatherHostNames.Standard),
                    Term.I(0),
                    Term.I(5),
                    Term.I(8),
                    Term.I(0),
                    runtime.MakeReference()
                )
            ));
            AllocatorGatherHostAccess.Require(count.Equals(Term.I(1)));
            runtime.Exit(ReferenceEquals(target, first) ? b : a, target.Process.Pid, Term.A(AllocatorGatherHostNames.Kill));
            AllocatorGatherHostAccess.Require(!target.Process.Completion.IsCompleted);
        }
        finally
        {
            release.Set();
            await ((Task)AllocatorGatherHostAccess.Get(batch, "Completion")).WaitAsync(AllocatorGatherHostNames.Deadline);
        }
        await target.Process.Completion.WaitAsync(AllocatorGatherHostNames.Deadline);
        object gather = AllocatorGatherHostAccess.Get(runtime, "allocatorGather434");
        AllocatorGatherHostAccess.Require((bool)AllocatorGatherHostAccess.Get(gather, "Drained"));
    }
}
