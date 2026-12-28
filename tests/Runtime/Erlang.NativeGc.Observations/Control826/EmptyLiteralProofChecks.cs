using System.Numerics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.EmptyLiteralProofNames;

namespace Erlang.Tests;

internal static class EmptyLiteralProofChecks
{
    private static readonly MethodInfo CaptureMethod = typeof(ProcessRuntime).Assembly.GetType(CaptureType, true)!
        .GetMethod(Capture, BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo AllocationCaptureMethod = typeof(ProcessRuntime).Assembly.GetType(CaptureType, true)!
        .GetMethod(AllocationCapture, BindingFlags.NonPublic | BindingFlags.Static)!;

    internal static async Task Run()
    {
        foreach (bool owned in new[] { false, true })
        {
            await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
            await using var peer = new RuntimeNodeFoundationHostActor(runtime);
            object peerHeap = Property(await peer.Ready, Heap);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(context =>
            {
                object heap = Property(context, Heap);
                Term stale;
                Term boxed;
                using (var frame = (IDisposable)Call(heap, Enter)!)
                {
                    AssertMutableToken(context, heap, frame);
                    AssertAdmittedList(frame);
                    Term binary = Own(frame, new BitString(new byte[OrdinaryBytes]));
                    Term integer = Own(frame, new Integer(BigInteger.One << IntegerShift));
                    boxed = integer;
                    ImmediateLeafChecks.AssertTracked(boxed);
                    Term number = Own(frame, new FloatTerm(1.5));
                    int headSlot = (int)Call(frame, Reserve)!;
                    var head = (Term)Call(
                        frame,
                        TupleMethod,
                        headSlot,
                        new Term[] { binary, integer, number }
                    )!;
                    AssertProof(heap, head, true);
                    Term small = Build(frame, head, SmallNodes);
                    Term large = Build(frame, head, LargeNodes);
                    AssertProof(heap, small, true);
                    AssertProof(heap, large, true);
                    RejectForeign(peerHeap, large);
                    AssertConstructorChildren(
                        heap,
                        owned,
                        small,
                        large
                    );
                    for (int index = 0; index < Warmup; index++)
                    {
                        CaptureEmpty(heap, small);
                        CaptureEmpty(heap, large);
                    }
                    // Synchronous actual Capture801 calls on this actor thread;
                    // the complete held graphs differ twofold in node count.
                    long first = Measure(heap, small);
                    long second = Measure(heap, large);
                    Require(first > 0 && second <= first + first / 2);
                    Console.WriteLine(string.Format(
                        Allocations,
                        owned,
                        first,
                        second
                    ));
                    Call(
                        heap,
                        Collect,
                        true,
                        Major
                    );
                    Require(((TupleTerm)((Cons)large).Head).Items[0] is BitString actual && actual.BitLength == OrdinaryBytes * 8);
                    stale = large;
                }
                Call(
                    heap,
                    Collect,
                    true,
                    Major
                );
                // Storage-backed integers cannot be classified by reading
                // their numeric payload after the underlying frame retires.
                ImmediateLeafChecks.AssertTracked(boxed);
                bool rejected = false;
                try
                {
                    CaptureValue(heap, stale);
                }
                catch (ObjectDisposedException)
                {
                    rejected = true;
                }
                Require(rejected);
                bool staleChild = false;
                try
                {
                    using IDisposable? unexpected = CaptureChildren(heap, [stale, Nil.Value]);
                }
                catch (ObjectDisposedException)
                {
                    staleChild = true;
                }
                Require(staleChild);
                AssertRetiredDescendant(heap, stale);
                InnerGraphChecks.Run(heap);

                return Task.FromResult(true);
            });
        }
    }

    private static void AssertRetiredDescendant(object heap, Term stale)
    {
        // An active off-heap header forces the publication pass to inspect
        // descendants. The stale block follows an otherwise portable prefix.
        using var frame = (IDisposable)Call(heap, Enter)!;
        Term external = Own(frame, new Pid(InnerGraphNames.Node, 1));
        Term branch = Term.Tuple(Term.I(1), Term.A(ConstructorAtom), stale);
        Term wrapper = Term.List(
            external,
            Nil.Value,
            branch,
            branch
        );

        static void Reject(Func<IDisposable?> visit)
        {
            try
            {
                using IDisposable? unexpected = visit();
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            throw new InvalidOperationException(InnerGraphNames.GraphFailure);
        }
        lock (Property(heap, Gate))
        {
            Reject(() => CaptureValue(heap, wrapper));
            Reject(() => (IDisposable?)Call(heap, InnerGraphNames.Validate, wrapper));
            Reject(() => (IDisposable?)Call(
                heap,
                InnerGraphNames.Publish,
                wrapper,
                true
            ));
        }
    }

    internal static void AssertNotCertified(object heap, Term value) => AssertProof(heap, value, false);

    internal static void AssertLiteralGraph(object heap, Term value)
    {
        AssertProof(heap, value, false);
        IDisposable? retained = CaptureValue(heap, value);
        try
        {
            Require(retained is not null);
        }
        finally
        {
            retained?.Dispose();
        }
    }

    internal static void RejectForeign(object heap, Term value)
    {
        bool rejected = false;
        try
        {
            CaptureValue(heap, value);
        }
        catch (InvalidOperationException error) when (error.Message == NoBackingClosureNames.Foreign)
        {
            rejected = true;
        }
        Require(rejected);
        bool foreignChild = false;
        try
        {
            using IDisposable? unexpected = CaptureChildren(heap, [value, Nil.Value]);
        }
        catch (InvalidOperationException error) when (error.Message == NoBackingClosureNames.Foreign)
        {
            foreignChild = true;
        }
        Require(foreignChild);
    }

    private static void AssertConstructorChildren(
        object heap,
        bool owned,
        Term small,
        Term large
    )
    {
        Term[] children = [small, Term.A(ConstructorAtom), Term.I(1), Nil.Value, large, small];
        lock (Property(heap, Gate))
        {
            long MeasureConstructor(bool useDirect)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int index = 0; index < Repeats; index++)
                {
                    using IDisposable? empty = useDirect
                        ? CaptureChildren(heap, children)
                        : CaptureValue(heap, new TupleTerm(children));
                    Require(empty is null);
                }

                return GC.GetAllocatedBytesForCurrentThread() - start;
            }

            _ = MeasureConstructor(true);
            _ = MeasureConstructor(false);
            long direct = MeasureConstructor(true);
            long synthetic = MeasureConstructor(false);
            Require(direct < synthetic);
            Console.WriteLine(string.Format(
                ConstructorCosts,
                owned,
                direct,
                synthetic
            ));
            Term intrinsic = (Term)Property(heap, Intrinsic);
            using IDisposable? retained = CaptureChildren(heap, [small, intrinsic, large, intrinsic, small]);
            Require(retained is not null);
        }
    }

    private static void AssertAdmittedList(object frame)
    {
        // Construction admission still records every distinct immediate and
        // every shared cell by identity. Only discovery omits empty leaves.
        Type construction = frame.GetType().Assembly.GetType(ConstructionType, true)!;
        Term a = Term.I(1);
        Term b = Term.I(1);
        Term shared = new Cons(a, b);
        Term root = Term.List(shared, shared, Nil.Value);
        object owner = construction.GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [frame.GetType(), typeof(Term)],
            null
        )!.Invoke([frame, root]);
        var admitted = construction.GetMethod(ContainsMethod, BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<Term, bool>>(owner);
        Require(admitted(root) && admitted(shared) && admitted(a) && admitted(b) && admitted(Nil.Value));
        Require(!admitted(Term.I(1)) && !admitted(new Cons(a, b)));
    }

    private static void AssertMutableToken(ProcessContext context, object heap, object frame)
    {
        Assembly runtimeAssembly = typeof(ProcessRuntime).Assembly;
        object token = Activator.CreateInstance(
            runtimeAssembly.GetType(TokenType, true)!,
            [Enum.ToObject(runtimeAssembly.GetType(FlagsType, true)!, 0), Nil.Value, 0L, context.Self, 0L]
        )!;
        lock (Property(heap, Gate))
        {
            var mutable = (Term)Call(heap, MakeMutableToken, token)!;
            Call(
                frame,
                Set,
                (int)Call(frame, Reserve)!,
                mutable
            );
            AssertNotCertified(heap, mutable);
            var enclosing = (Term)Call(
                frame,
                TupleMethod,
                (int)Call(frame, Reserve)!,
                new Term[] { mutable }
            )!;
            AssertNotCertified(heap, enclosing);
        }
    }

    private static Term Own(object frame, Term value)
        => (Term)Call(
            frame,
            Adopt,
            (int)Call(frame, Reserve)!,
            value
        )!;

    private static Term Build(object frame, Term head, int count)
    {
        int root = (int)Call(frame, Reserve)!;
        Term value = Nil.Value;
        for (int index = 0; index < count; index++)
            value = (Term)Call(
                frame,
                ConsMethod,
                root,
                head,
                value
            )!;

        return value;
    }

    private static long Measure(object heap, Term value)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < Repeats; index++) CaptureEmpty(heap, value);

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void CaptureEmpty(object heap, Term value)
    {
        IDisposable? unexpected = CaptureValue(heap, value);
        try
        {
            Require(unexpected is null);
        }
        finally
        {
            unexpected?.Dispose();
        }
    }

    private static IDisposable? CaptureValue(object heap, Term value)
        => InvokeCapture(CaptureMethod, [heap, value, null]);

    internal static IDisposable? CaptureChildren(object heap, Term[] children)
    {
        lock (Property(heap, Gate)) return InvokeCapture(AllocationCaptureMethod, [heap, children]);
    }

    private static IDisposable? InvokeCapture(MethodInfo method, object?[] arguments)
    {
        try
        {
            return (IDisposable?)method.Invoke(null, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static void AssertProof(object heap, Term value, bool expected)
    {
        object storage = heap.GetType().GetMethod(Storage, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, [value])!;
        Require((bool)Property(storage, Proof) == expected);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(Failure);
    }
}
