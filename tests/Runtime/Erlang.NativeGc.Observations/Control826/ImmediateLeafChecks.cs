using System.Numerics;
using System.Reflection;
using static Erlang.Tests.ImmediateLeafNames;

namespace Erlang.Tests;

internal static class ImmediateLeafChecks
{
    private delegate bool TryPop(out Term? value);

    private sealed class Extension : Term { }

    private static readonly Type Traversal = typeof(ProcessRuntime).Assembly.GetType(ResourceTraversal, true)!;
    private const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly MethodInfo Pop = Traversal.GetMethod(PopMethod, Members)!;
    private static readonly MethodInfo Children = Traversal.GetMethod(Enqueue, Members)!;
    private static readonly ConstructorInfo Create = Traversal.GetConstructor(
        Members,
        null,
        [typeof(Term)],
        null
    )!;

    internal static async Task Run()
    {
        var peer = new Pid(Node, 1);
        Atom marker = Term.A(Marker);
        var large = new Integer(BigInteger.One << LargeShift);
        var payload = new BitString(new byte[] { 1, 2, 3 });
        Term tuple = Term.Tuple(
            marker,
            peer,
            large,
            payload
        );
        Term tail = Term.List(tuple, Nil.Value, tuple);
        Term shared = Cons.From(Enumerable.Repeat<Term>(Term.I(1), Count), tail);
        Term distinct = Cons.From(Enumerable.Range(0, Count).Select(_ => new Integer(1)), tail);

        await using var vm = new ProcessRuntime();
        object known = Property(vm, Known);
        object names = Property(vm, Atoms);
        var observe = Observer(known);
        Require(!(bool)Call(names, Exists, Marker)!);
        observe(distinct);
        Require((bool)Call(names, Exists, Marker)! && (bool)Call(names, Exists, Node)!);
        Require(((IReadOnlyList<string>)Call(known, NodeSnapshot)!).Contains(Node));
        bool sameNodeCost = ObserveCost(
            ObserveMethod,
            observe,
            shared,
            distinct
        );

        bool immediateVisited = false;

        void Discover(Term input)
        {
            object traversal = Create.Invoke([input]);
            var pop = Pop.CreateDelegate<TryPop>(traversal);
            var children = Children.CreateDelegate<Action<Term>>(traversal);
            int peers = 0, binaries = 0, big = 0, nodes = 0;
            while (pop(out Term? node))
            {
                Require(++nodes < 4 * Count);
                if (ReferenceEquals(node, peer)) peers++;
                if (ReferenceEquals(node, payload)) binaries++;
                if (ReferenceEquals(node, large)) big++;
                if (node is Nil || node is Integer && !ReferenceEquals(node, large)) immediateVisited = true;
                children(node!);
            }
            Require(peers == 1 && binaries == 1 && big == 1);
        }

        bool sameResourceCost = ObserveCost(
            ResourceTraversal,
            Discover,
            shared,
            distinct
        );
        var escape = Method<Func<ProcessRuntime, Term, bool>>(Escape, CanMaterializeMethod);
        var detach = Method<Func<Term, bool>>(Escape, RequiresDetachMethod);
        var copy = Method<Func<ProcessRuntime, Term, Term>>(DetachedCopy, DetachedMethod);
        // The public constructor makes an immutable copy. This deliberately
        // malformed test-only cycle never goes to the occurrence-copy path.
        TupleTerm cycle = Term.Tuple(tuple, Nil.Value);
        ((IList<Term>)Property(cycle.Items, nameof(TupleTerm.Items)))[1] = cycle;
        Require(ReferenceEquals(cycle.Items[1], cycle));
        Discover(cycle);
        observe(cycle);
        Require(escape(vm, cycle) && !detach(cycle));
        Require(!escape(vm, new Cons(Term.I(1), new Extension())));
        Require(!escape(vm, new Cons(new Extension(), Nil.Value)));
        Require(!detach(distinct));
        Term detached = copy(vm, distinct);
        Require(escape(vm, distinct) && detached.Equals(distinct) && !ReferenceEquals(detached, distinct));
        Term[] copiedTail = Cons.Items(detached).Skip(Count).ToArray();
        Require(copiedTail is [TupleTerm first, Nil, TupleTerm second]
            && !ReferenceEquals(first, second)
            && !ReferenceEquals(first, tuple)
            && !ReferenceEquals(second, tuple));
        ObserveCost(
            CanMaterializeMethod,
            value => Require(escape(vm, value)),
            shared,
            distinct
        );
        ObserveCost(
            RequiresDetachMethod,
            value => Require(!detach(value)),
            shared,
            distinct
        );
        ObserveCost(
            DetachedMethod,
            value => GC.KeepAlive(copy(vm, value)),
            shared,
            distinct
        );
        GC.KeepAlive(peer);
        BigInteger bound = BigInteger.One << (IntPtr.Size * ByteBits - TagBits);
        AssertTracked(new Integer(-bound - 1));
        AssertTracked(new Integer(bound));
        AssertTracked(marker);
        Require(!immediateVisited && sameNodeCost && sameResourceCost);
        Require(!Visit(new Integer(-bound)) && !Visit(new Integer(bound - 1)) && !Visit(Nil.Value));
    }

    internal static void AssertTracked(Term value) => Require(Visit(value));

    private static bool Visit(Term value)
    {
        var pop = Pop.CreateDelegate<TryPop>(Create.Invoke([value]));
        if (!pop(out Term? actual)) return false;
        Require(ReferenceEquals(value, actual) && !pop(out _));

        return true;
    }

    // Called from the existing module retirement control on both profiles.
    // These inspections may read a retained root. They must never prolong it.
    internal static void AssertLive(ProcessRuntime runtime, Term literal, Term portable)
    {
        var escape = Method<Func<ProcessRuntime, Term, bool>>(Escape, CanMaterializeMethod);
        var detach = Method<Func<Term, bool>>(Escape, RequiresDetachMethod);
        var copy = Method<Func<ProcessRuntime, Term, Term>>(DetachedCopy, DetachedMethod);
        Term wrapper = Term.List(Term.I(1), literal, literal);
        Observer(Property(runtime, Known))(wrapper);
        Require(escape(runtime, wrapper) && detach(wrapper));
        Term[] result = Cons.Items(copy(runtime, wrapper)).ToArray();
        Require(result[1].Equals(portable) && result[2].Equals(portable));
        Require(!ReferenceEquals(result[1], result[2]) && !ReferenceEquals(result[1], literal));
    }

    internal static void AssertRetired(ProcessRuntime runtime, Term literal)
    {
        var escape = Method<Func<ProcessRuntime, Term, bool>>(Escape, CanMaterializeMethod);
        var detach = Method<Func<Term, bool>>(Escape, RequiresDetachMethod);
        var copy = Method<Func<ProcessRuntime, Term, Term>>(DetachedCopy, DetachedMethod);
        Term wrapper = Term.List(Term.I(1), literal, literal);
        var observe = Observer(Property(runtime, Known));
        Reject(() => observe(wrapper));
        Reject(() => escape(runtime, wrapper));
        Reject(() => detach(wrapper));
        Reject(() => copy(runtime, wrapper));

        static void Reject(Action operation)
        {
            try
            {
                operation();
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            throw new InvalidOperationException(Failure);
        }
    }

    private static Action<Term> Observer(object known)
        => known.GetType().GetMethod(ObserveMethod)!.CreateDelegate<Action<Term>>(known);

    private static T Method<T>(string type, string name) where T : Delegate
        => typeof(ProcessRuntime).Assembly.GetType(type, true)!
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<T>();

    private static bool ObserveCost(
        string label,
        Action<Term> operation,
        Term shared,
        Term distinct
    )
    {
        long Cost(Term input)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < Repeats; index++) operation(input);

            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        _ = Cost(shared);
        _ = Cost(distinct);
        long first = Cost(shared);
        long second = Cost(distinct);
        Console.WriteLine(string.Format(
            Measurement,
            label,
            first,
            second
        ));

        return second <= first + first / 2;
    }

    private static object Property(object owner, string name)
        => owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;

    private static object? Call(object owner, string name, params object[] arguments)
        => owner.GetType().GetMethod(name, Members | BindingFlags.Public)!.Invoke(owner, arguments);

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }
}
