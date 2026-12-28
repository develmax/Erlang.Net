using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;
using Root = Erlang.Tests.AllocationTestNames;
using Limit = Erlang.Tests.MinimumHeapFlagNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Repromotion()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        object arena = Get(runtime, Names.HeapStorage);
        foreach (bool pooled in new[] { false, true })
        {
            if (pooled) Call(arena, Names.Activate, (ulong)Names.Threshold);
            foreach (int retained in new[] { 3, 4, 5, 6 })
            {
                await using var actor = new RuntimeNodeFoundationHostActor(runtime);
                await actor.Invoke(context =>
                {
                    void Sweep(bool major, bool sleep = false) => Call(
                        runtime,
                        Names.Sweep,
                        context,
                        major,
                        0UL,
                        true,
                        sleep,
                        false
                    );

                    object Span(int words) => ((Array)Call(arena, Names.Capture)!).Cast<object>()
                        .Single(row => (ulong)Get(row, Names.Span) == (ulong)(words * IntPtr.Size));

                    object heap = Get(context, OwnedGuestNames.Heap);
                    using var frame = (IDisposable)Call(heap, Root.Enter)!;
                    int slot = (int)Call(frame, Root.Reserve)!;
                    var source = Term.List(Enumerable.Range(1, 6).Select(i => (Term)Term.I(i)).ToArray());
                    Call(
                        frame,
                        Root.Set,
                        slot,
                        source
                    );
                    Term live = (Term)Call(frame, Root.Read, slot)!;
                    Sweep(true);
                    Sweep(false);
                    object old = Span(38);
                    Require((string)Get(old, Names.Kind) == AllocatorGatherNames.OldHeapType);
                    Require((old.GetType().GetProperty(Names.Placement, Flags)!.GetValue(old) is not null) == pooled);
                    for (int i = retained; i < 6; i++)
                        live = ((Cons)live).Tail;
                    Call(
                        frame,
                        Root.SetLocal,
                        slot,
                        live
                    );
                    var limit = new MapTerm(new Dictionary<Term, Term>
                    {
                        [Term.A(Limit.Size)] = Term.I(233),
                        [Term.A(AllocatorGatherHostNames.Kill)] = Term.A(Limit.Disabled),
                        [Term.A(Limit.Logger)] = Term.A(Limit.Disabled)
                    });
                    Call(context, Names.ChangeMaximum, limit);
                    // The existing 233 + 38 words exceed the copy budget.
                    // The old slab survives and becomes ordinary heap storage.
                    Sweep(true, true);
                    Require((string)Get(Span(38), Names.Kind) == AllocatorGatherNames.HeapType);
                    object sleep = Call(heap, ProcLibHibernateLimitNames.Begin, true)!;
                    try
                    {
                        int compact = 2 * retained + 5;
                        Require((long)Get(heap, OwnedGuestNames.Capacity) == compact);
                        Require((string)Get(Span(compact), Names.Kind) == AllocatorGatherNames.HeapType);
                    }
                    finally
                    {
                        Call(heap, ProcLibHibernateLimitNames.End, sleep);
                    }
                    // Only the 13 and 15 word cases can shrink in place to
                    // the requested 12 old words. Both neighbours keep aliases.
                    Sweep(false);
                    if (retained is 4 or 5)
                    {
                        Require((long)Get(heap, Limit.Capacity) == 233);
                        Require((string)Get(Span(12), Names.Kind) == AllocatorGatherNames.OldHeapType);
                    }
                    Require(ReferenceEquals(Call(frame, Root.Read, slot), live));
                    Require(live.Equals(Term.List(Enumerable.Range(7 - retained, retained).Select(i => (Term)Term.I(i)).ToArray())));
                    Call(frame, Root.Clear, slot);
                    Sweep(true);

                    return true;
                });
            }
        }
    }
}
