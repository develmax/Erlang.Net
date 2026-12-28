using static Erlang.Tests.LinearConstructionNames;

namespace Erlang.Tests;

internal static partial class LinearConstructionChecks
{
    internal static async Task InlinePayloads()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var foreign = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.Invoke(context =>
        {
            object heap = Property(context, Heap), registry = Property(runtime, Registry);
            using var frame = (IDisposable)Call(heap, Enter)!;

            int Slot() => (int)Call(frame, Reserve)!;

            object Counters() => Property(registry, Traversal);

            object Backings() => Call(registry, Snapshot, heap)!;

            long Live() => Number(Counters(), References);

            bool LocalOnly(Term root, ProcessRuntime vm) => (bool)Call(
                heap,
                QueueCustodyNames.CanSkip,
                root,
                Property(root, QueueCustodyNames.Storage),
                Property(vm, QueueCustodyNames.KnownNodes)
            )!;

            var first = new BitString([0, 255, 192], 18);
            var second = new BitString(Enumerable.Range(0, 64).Select(i => (byte)i).ToArray());
            Term list = Term.List(Enumerable.Range(0, 256).Select(i => Term.Tuple(Term.I(i), i % 2 == 0 ? first : second)).ToArray());
            Term source = Term.Tuple(
                list,
                list,
                first,
                second
            );
            long before = Live();
            int original = Slot();
            Term graph = (Term)Call(
                frame,
                Adopt,
                original,
                source
            )!;
            Check(graph.Equals(source) && Live() == before + 1);
            Check(LocalOnly(graph, runtime) && !LocalOnly(graph, foreign));
            Check(Number(Backings(), Distinct) == 1 && Number(Backings(), Bytes) == 0);

            // The first publication already owns a lease. An additional root
            // must acquire its own handle and survive retirement of the first.
            int other = Slot();
            object start = Counters();
            Call(
                frame,
                Set,
                other,
                graph
            );
            object end = Counters();
            Check(Number(end, Visits) - Number(start, Visits) == 1);
            Check(Number(end, Retains) - Number(start, Retains) == 1);
            Check(Live() == before + 2 && Number(Backings(), Distinct) == 1);
            Call(frame, Clear, original);
            Call(heap, Collect);
            Check(Live() == before + 1 && graph.Equals(source) && LocalOnly(graph, runtime));

            // Put the inline tree on both sides of distinct off-heap binaries
            // and a name. Only its own repeated sentinel may be deduplicated.
            int left = Slot(), right = Slot(), mixedSlot = Slot();
            var a = new BitString(new byte[BackingBytes]);
            var b = new BitString(new byte[BackingBytes + 1]);
            Term l = (Term)Call(
                frame,
                Adopt,
                left,
                a
            )!;
            Term r = (Term)Call(
                frame,
                Adopt,
                right,
                b
            )!;
            Atom atom = Term.A(QueueCustodyNames.AtomName);
            Term mixed = (Term)Call(
                frame,
                QueueCustodyNames.CreateTuple,
                mixedSlot,
                new[] { graph, l, atom, graph, r }
            )!;
            Check(!LocalOnly(mixed, runtime));
            Check(Live() == before + 6 && Number(Backings(), Distinct) == 3);
            Call(frame, Clear, other);
            Call(frame, Clear, left);
            Call(frame, Clear, right);
            Call(heap, Collect);
            Check(Live() == before + 3 && Number(Backings(), Bytes) == 2 * BackingBytes + 1);
            Check(mixed.Equals(Term.Tuple(
                source,
                a,
                atom,
                source,
                b
            )));
            Check(ReferenceEquals(((TupleTerm)mixed).Items[0], ((TupleTerm)mixed).Items[3]));
            // Reuse one slot so the mixed tail is reachable only through
            // physical cons cells during relocation. Each prefix head has
            // the inline backing. Its final tail must still be inspected.
            Term chain = mixed;
            for (int i = 0; i < 256; i++)
                chain = (Term)Call(
                    frame,
                    QueueCustodyNames.CreateCons,
                    mixedSlot,
                    graph,
                    chain
                )!;
            Check(!LocalOnly(chain, runtime));
            Call(heap, Collect);
            Check(Live() == before + 3 && Number(Backings(), Distinct) == 3);
            start = Counters();
            Call(
                frame,
                Set,
                other,
                chain
            );
            end = Counters();
            long walked = Number(end, Visits) - Number(start, Visits);
            Check(walked is > 1 and <= 8 && Live() == before + 6);
            Call(frame, Clear, mixedSlot);
            Call(heap, Collect);
            Check(Live() == before + 3 && Number(Backings(), Bytes) == 2 * BackingBytes + 1);
            for (int i = 0; i < 256; i++)
            {
                var cell = (Cons)chain;
                Check(ReferenceEquals(cell.Head, graph));
                chain = cell.Tail;
            }
            Check(ReferenceEquals(chain, mixed));
            Check(((TupleTerm)chain).Items[1].Equals(a) && ((TupleTerm)chain).Items[4].Equals(b));
            Call(frame, Clear, other);
            Call(heap, Collect);
            Check(Live() == before && Number(Backings(), Distinct) == 0);
            try
            {
                Call(runtime, QueueCustodyNames.Observe, graph);
                throw new InvalidOperationException(Failure);
            }
            catch (ObjectDisposedException)
            {
                // A stale constructor witness cannot authenticate a dead root.
            }

            return true;
        });
    }
}
