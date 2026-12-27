using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Erlang;
using Erlang.Tests;
using static Erlang.Tests.LinearConstructionNames;

const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
static object Property(object target, string name)
    => target.GetType().GetProperty(name, members)!.GetValue(target)!;

static object Invoke(object target, string name, params object[] args)
    => target.GetType().GetMethod(name, members)!.Invoke(target, args)!;

static void Require(bool condition)
{
    if (!condition) throw new InvalidOperationException("Unexpected roots, values or lease accounting");
}

await using var vm = OwnedGuestRuntimeFactory.Create();
await using var actor = new RuntimeNodeFoundationHostActor(vm);
var rows = new List<object>();
foreach (int n in new[] { 8, 64, 256, 1024 })
{
    await actor.Invoke(context =>
    {
        object heap = Property(context, Heap), registry = Property(vm, Registry);

        object State() => Property(registry, Traversal);

        long Value(object state, string key) => (long)Property(state, key);
        var before = State();
        using var frame = (IDisposable)Invoke(heap, Enter);

        int Slot() => (int)Invoke(frame, Reserve);

        Term AdoptInto(int slot, Term value) => (Term)Invoke(
            frame,
            Adopt,
            slot,
            value
        );
        int storage = Slot(), root = Slot(), tail = Slot(), additional = Slot();
        var payload = new BitString([202, 128], 9);
        var record = Term.Tuple(Term.I(144), payload);
        var a = new BitString(new byte[65]);
        var b = new BitString(new byte[66]);
        var mixed = Term.Tuple(a, Term.A("end"), b);
        Term item = AdoptInto(storage, record);
        Term suffix = AdoptInto(tail, mixed);
        var cons = frame.GetType().GetMethod(QueueCustodyNames.CreateCons, members)!;

        void Sample(bool external)
        {
            Term list = external ? suffix : Nil.Value;
            for (int i = 0; i < n; ++i)
                list = (Term)cons.Invoke(frame, [root, item, list])!;
            Invoke(heap, Collect);
            int expected = external ? 3 : 1;
            var start = State();
            const int rounds = 32;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long stamp = Stopwatch.GetTimestamp();
            for (int i = 0; i < rounds; ++i)
                Invoke(
                    frame,
                    Set,
                    additional,
                    list
                );
            var elapsed = Stopwatch.GetElapsedTime(stamp);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var end = State();
            long visits = Value(end, Visits) - Value(start, Visits);
            long operations = Value(end, Retains) - Value(start, Retains);
            long handles = Value(end, References) - Value(start, References);
            Require(operations == rounds && handles == expected);
            var snapshot = Invoke(registry, Snapshot, heap);
            Require(Value(snapshot, Bytes) == 131 && (int)Property(snapshot, Distinct) == 3);
            Invoke(frame, Clear, root);
            Invoke(heap, Collect);
            for (int i = 0; i < n; i++)
            {
                var cell = (Cons)list;
                Require(ReferenceEquals(cell.Head, item) && item.Equals(record));
                list = cell.Tail;
            }
            Require(external ? ReferenceEquals(list, suffix) && suffix.Equals(mixed) : list is Nil);
            Invoke(frame, Clear, additional);
            Invoke(heap, Collect);
            rows.Add(new
            {
                n,
                external,
                rounds,
                visits,
                operations,
                handles,
                bytes,
                microseconds = (long)elapsed.TotalMicroseconds
            });
        }

        Sample(false);
        Sample(true);
        Invoke(frame, Clear, tail);
        Invoke(frame, Clear, storage);
        Invoke(heap, Collect);
        Require(Value(State(), References) == Value(before, References));

        return true;
    });
}

Console.WriteLine(JsonSerializer.Serialize(rows));
