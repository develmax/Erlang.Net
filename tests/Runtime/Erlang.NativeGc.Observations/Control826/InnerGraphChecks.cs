using System.Collections;
using System.Numerics;
using System.Reflection;
using static Erlang.Tests.EmptyLiteralProofNames;
using static Erlang.Tests.InnerGraphNames;

namespace Erlang.Tests;

internal static class InnerGraphChecks
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(object heap)
    {
        using var frame = (IDisposable)Call(heap, Enter);

        Term Own(Term value)
            => (Term)Call(
                frame,
                Adopt,
                (int)Call(frame, Reserve),
                value
            );
        var peer = Own(new Pid(Node, 1));
        var boxed = Own(new Integer(BigInteger.One << IntegerShift));
        Term payload = Term.Tuple(Term.A(ConstructorAtom), peer, boxed);
        Term suffix = Term.List(payload, payload);
        Term shared = Cons.From(Enumerable.Repeat<Term>(new Integer(Character), Count), suffix);
        Term distinct = Cons.From(Enumerable.Range(0, Count).Select(_ => new Integer(Character)), suffix);
        var capture = typeof(ProcessRuntime).Assembly.GetType(CaptureType, true)!
            .GetMethod(Capture, BindingFlags.Static | BindingFlags.NonPublic)!;
        var validate = heap.GetType().GetMethod(Validate, Instance)!;
        var publish = heap.GetType().GetMethod(Publish, Instance)!;
        // This synthetic cycle reaches only the identity-deduplicated walks.
        // It is never sent, imported, formatted or serialized.
        TupleTerm cycle = Term.Tuple(payload, Nil.Value);
        ((IList<Term>)Property(cycle.Items, nameof(TupleTerm.Items)))[1] = cycle;
        Require(ReferenceEquals(cycle.Items[1], cycle));
        lock (Property(heap, Gate))
        {
            // The admitted external PID supplies an actual live off-heap
            // header, so the publication guard cannot bypass this graph.
            var headers = (IDictionary)heap.GetType().GetField(HeaderTable, Instance)!.GetValue(heap)!;
            Require(headers.Count > 0);
            int before = headers.Count;
            bool matching = true;

            void Inspect(string label, Action<Term> check)
            {
                check(cycle);
                check(Term.List(
                    Nil.Value,
                    boxed,
                    peer,
                    Term.I(1),
                    Term.A(ConstructorAtom)
                ));
                _ = Cost(check, shared);
                _ = Cost(check, distinct);
                long first = Cost(check, shared);
                long second = Cost(check, distinct);
                Require(first > 0 && second > 0 && headers.Count == before);
                Console.WriteLine(string.Format(
                    Output,
                    label,
                    first,
                    second,
                    before
                ));
                matching &= second <= first + first / 2;
            }
            Inspect(CaptureLabel, value => ExpectEmpty(capture.Invoke(null, [heap, value, null])));
            Inspect(ValidateLabel, value => ExpectEmpty(validate.Invoke(heap, [value])));
            Inspect(PublishLabel, value => ExpectEmpty(publish.Invoke(heap, [value, true])));
            if (!matching) throw new InvalidOperationException(Retained);
        }
    }

    private static object Property(object subject, string name)
        => subject.GetType().GetProperty(name, Instance)!.GetValue(subject)!;

    private static object Call(object receiver, string name, params object[] arguments)
        => receiver.GetType().GetMethod(name, Instance)!.Invoke(receiver, arguments)!;

    private static long Cost(Action<Term> check, Term graph)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int n = 0; n < Repeats; n++) check(graph);

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void ExpectEmpty(object? result)
    {
        (result as IDisposable)?.Dispose();
        Require(result is null);
    }

    private static void Require(bool success)
    {
        if (!success) throw new InvalidOperationException(GraphFailure);
    }
}
