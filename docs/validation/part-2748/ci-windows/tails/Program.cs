using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Erlang;
using Erlang.Tests;
using static Erlang.Tests.LinearConstructionNames;

const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
const BindingFlags statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
static object Property(object target, string name)
    => target.GetType().GetProperty(name, members)!.GetValue(target)!;

static object Invoke(object target, string name, params object[] args)
    => target.GetType().GetMethod(name, members)!.Invoke(target, args)!;

static void Require(bool condition)
{
    if (!condition)
        throw new InvalidOperationException("Unexpected resource lifetime or release order");
}

var tests = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var fixtureType = tests.GetType("Erlang.Tests.NativeMagicReferenceFixture", true)!;
var access = tests.GetType("Erlang.Tests.NativeResourceLifetimeAccess", true)!;
var fields = tests.GetType("Erlang.Tests.NativeResourceLifetimeNames", true)!;
var resourceSize = (int)fields.GetField("PayloadBytes", statics)!.GetRawConstantValue()!;
var rows = new List<object>();
foreach (int depth in new[] { 1, 32, 257 })
{
    Func<object, Task> work = async fixture =>
    {
        // The local test fixture creates its own payload without loading a NIF.
        var runtime = (ProcessRuntime)Property(fixture, "Runtime");
        var data = Invoke(fixture, "CreatePayload");
        nint pointer = (nint)Property(data, "Pointer524");
        var contents = Enumerable.Range(0, resourceSize).Select(i => (byte)(i ^ 53)).ToArray();
        Marshal.Copy(
            contents,
            0,
            pointer,
            contents.Length
        );
        var view = (BitString)access.GetMethod("Binary", statics)!.Invoke(null, [runtime, data])!;
        var retired = (Task)Property(data, "Retired524");
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object heap = Property(context, Heap), registry = Property(runtime, Registry);
            using var frame = (IDisposable)Invoke(heap, Enter);

            int Slot() => (int)Invoke(frame, Reserve);

            long Live() => (long)Property(Property(registry, Traversal), References);

            Term AdoptInto(int index, Term term) => (Term)Invoke(
                frame,
                Adopt,
                index,
                term
            );

            async Task Sweep(bool minor = false)
            {
                if (minor)
                    await context.Runtime.Modules.Call(
                        context,
                        "erlang",
                        "garbage_collect",
                        context.Self,
                        Term.List(Term.Tuple(Term.A("type"), Term.A("minor")))
                    );
                else
                    await context.Runtime.Modules.Call(context, "erlang", "garbage_collect");
            }

            long start = Live();
            int itemSlot = Slot(), listSlot = Slot(), oldSlot = Slot();
            Term item = AdoptInto(itemSlot, Term.Tuple(Term.I(depth), new BitString([192], 2)));
            Term list = AdoptInto(listSlot, view);
            var tail = (BitString)list;
            Term old = AdoptInto(oldSlot, new BitString(new byte[65]));
            for (int i = 0; i < depth; ++i)
                list = (Term)Invoke(
                    frame,
                    QueueCustodyNames.CreateCons,
                    listSlot,
                    item,
                    list
                );
            Invoke(frame, Clear, itemSlot);
            Invoke(fixture, "ReleaseNative");
            long before = Live();
            await Sweep();
            Require(!retired.IsCompleted && Live() == before);
            // Ownership of the previous value must survive a failed publication.
            using (var temporary = (IDisposable)Invoke(heap, Enter))
            {
                var proof = Invoke(temporary, Begin, list);
                bool rejected = false;
                lock (Property(heap, Gate))
                {
                    Term rogue = (Term)Invoke(
                        heap,
                        LinearConstructionNames.CreateCons,
                        new BitString(new byte[66]),
                        list
                    );
                    try
                    {
                        Invoke(proof, Publish, rogue);
                    }
                    catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException)
                    {
                        rejected = true;
                    }
                }
                Require(rejected && ReferenceEquals(Invoke(frame, Read, oldSlot), old));
            }
            Require(Live() == before && !retired.IsCompleted);
            Invoke(
                frame,
                Set,
                oldSlot,
                list
            );
            Invoke(frame, Clear, listSlot);
            await Sweep(true);
            await Sweep();
            Require(!retired.IsCompleted && pointer == (nint)Property(data, "Pointer524"));
            Term current = (Term)Invoke(frame, Read, oldSlot);
            Require(ReferenceEquals(list, current));
            for (int i = 0; i < depth; ++i)
            {
                var cell = (Cons)current;
                Require(ReferenceEquals(cell.Head, item));
                current = cell.Tail;
            }
            Require(ReferenceEquals(current, tail) && tail.ToArray().SequenceEqual(contents));
            Invoke(frame, Clear, oldSlot);
            await Sweep();
            await retired.WaitAsync(TimeSpan.FromSeconds(10));
            Require(Live() == start);
            bool stale = false;
            try
            {
                _ = tail.BitLength;
            }
            catch (ObjectDisposedException)
            {
                stale = true;
            }
            Require(stale);
            rows.Add(new { depth, resourceSize, rejected = true, stale, retired = retired.IsCompletedSuccessfully, liveDelta = Live() - start });

            return true;
        });
    };
    await (Task)fixtureType.GetMethod("Run", statics)!.Invoke(null, [work])!;
}
Console.WriteLine(JsonSerializer.Serialize(rows));
