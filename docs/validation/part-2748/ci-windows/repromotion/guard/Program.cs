using Erlang;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using static Erlang.Term;

const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
object Get(object x, string name) => x.GetType().GetProperty(name, Flags)?.GetValue(x) ?? x.GetType().GetField(name, Flags)?.GetValue(x) ?? throw new InvalidOperationException(name);
object? Call(object x, string name, params object?[] args)
{
    var method = x.GetType().GetMethods(Flags).Single(t => t.Name == name && t.GetParameters().Length == args.Length);
    try
    {
        return method.Invoke(x, args);
    }
    catch (TargetInvocationException cause)
    {
        ExceptionDispatchInfo.Capture(cause.InnerException!).Throw();
        throw;
    }
}
var config = new ProcessRuntimeOptions { ManagedOnly = true };
typeof(ProcessRuntimeOptions).GetProperty("OwnedTermsPilot506", Flags)!.SetValue(config, true);
await using var vm = new ProcessRuntime(config);
object arena = Get(vm, "HeapStorage");
var errors = 0;
foreach (bool shared in new[] { false, true })
{
    if (shared) Call(arena, "Activate", 65536UL);
    foreach (string operation in new[] { "direct", "normal", "packed", "fallback" })
    {
        const int retained = 4;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actor = vm.Spawn(context =>
        {
            try
            {
                var heap = Get(context, "TermHeap506");
                using var frame = (IDisposable)Call(heap, "Enter")!;
                int slot = (int)Call(frame, "Reserve")!;
                var raw = List(Enumerable.Range(1, 6).Select(i => (Term)I(i)).ToArray());
                Call(
                    frame,
                    "Set",
                    slot,
                    raw
                );
                Term root = (Term)Call(frame, "Read", slot)!;

                void Observe(string where)
                {
                    var spans = ((IEnumerable)Call(arena, "CaptureWindow")!).Cast<object>()
                        .Select(x => new { kind = Get(x, "Type"), bytes = Get(x, "Bytes") }).ToArray();
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        operation,
                        shared,
                        retained,
                        where,
                        capacity = Get(heap, "CapacityWords"),
                        young = Get(heap, "YoungCapacityWords"),
                        state = Get(heap, "GenerationSnapshot508").ToString(),
                        spans
                    }));
                }

                void Sweep(bool full, bool hibernate = false) => Call(
                    vm,
                    "CollectAtProcessSafePoint",
                    context,
                    full,
                    0UL,
                    true,
                    hibernate,
                    false
                );
                Observe("start");
                Sweep(true);
                Sweep(false);
                Observe("promoted");
                for (int i = retained; i < 6; i++) root = ((Cons)root).Tail;
                Call(
                    frame,
                    "SetLocalGraph507",
                    slot,
                    root
                );
                var original = List(Enumerable.Range(7 - retained, retained).Select(i => (Term)I(i)).ToArray());
                var limit = new MapTerm(new Dictionary<Term, Term> { { A("size"), I(233) }, { A("kill"), A("false") }, { A("error_logger"), A("false") } });
                if (operation == "fallback")
                    Call(context, "ChangeMaximumHeap", limit);
                if (operation != "direct")
                    Sweep(true, operation == "packed");
                if (operation is "direct" or "packed")
                {
                    var sleep = Call(heap, "BeginHibernate", true)!;
                    try
                    {
                        Observe("resting");
                    }
                    finally
                    {
                        Call(heap, "EndHibernate", sleep);
                    }
                }
                Observe("after");
                if (!ReferenceEquals(Call(frame, "Read", slot), root) || !root.Equals(original))
                    throw new InvalidOperationException("alias");
                var stale = ((IEnumerable)Call(arena, "CaptureWindow")!).Cast<object>().Any(x => (string)Get(x, "Type") == "old_heap");
                if (stale) errors++;
                Call(frame, "Clear", slot);
                Sweep(true);
                done.TrySetResult(true);
            }
            catch (Exception ex)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { operation, shared, retained, error = ex.GetType().Name, ex.Message, ex.StackTrace }));
                done.TrySetResult(false);
            }

            return ValueTask.FromResult<Term>(Nil.Value);
        });
        if (!await done.Task.WaitAsync(TimeSpan.FromSeconds(12))) errors++;
        var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(12));
        if (!reason.Equals(A("normal"))) throw new InvalidOperationException(reason.ToString());
    }
}
vm.AssertManagedOnly();
await vm.DisposeAsync();
if (((Array)Call(arena, "CaptureWindow")!).Length != 0) throw new InvalidOperationException("leaked actor span");
var restore = arena.GetType().GetMethod("ReturnToHeap", Flags);
if (restore != null)
{
    var local = Activator.CreateInstance(
        arena.GetType(),
        Flags,
        null,
        ["eheap_alloc"],
        null
    )!;
    var another = Activator.CreateInstance(
        arena.GetType(),
        Flags,
        null,
        ["eheap_alloc"],
        null
    )!;
    foreach (bool pooled in new[] { false, true })
    {
        if (pooled) Call(local, "Activate", 65536UL);
        foreach (string type in new[] { "heap", "old_heap", "fragment" })
        {
            nint address = (nint)Call(
                local,
                "Allocate",
                type,
                1024UL
            )!;
            try
            {
                void Reject(Action f)
                {
                    bool rejected = false;
                    try
                    {
                        f();
                    }
                    catch (InvalidOperationException)
                    {
                        rejected = true;
                    }
                    if (!rejected) throw new InvalidOperationException("accepted wrong owner");
                }
                Reject(() => Call(
                    another,
                    "ReturnToHeap",
                    address,
                    (nuint)1024
                ));
                Reject(() => Call(
                    local,
                    "ReturnToHeap",
                    address,
                    (nuint)512
                ));
                Reject(() => Call(
                    local,
                    "ReturnToHeap",
                    address + 1,
                    (nuint)1024
                ));
                if (type != "old_heap") Reject(() => Call(
                    local,
                    "ReturnToHeap",
                    address,
                    (nuint)1024
                ));
                else
                {
                    Call(
                        local,
                        "ReturnToHeap",
                        address,
                        (nuint)1024
                    );
                    Reject(() => Call(
                        local,
                        "ReturnToHeap",
                        address,
                        (nuint)1024
                    ));
                }
                object span = ((IEnumerable)Call(local, "CaptureWindow")!).Cast<object>().Single();
                if ((string)Get(span, "Type") != (type == "old_heap" ? "heap" : type) || (ulong)Get(span, "Bytes") != 1024)
                    throw new InvalidOperationException("wrong metadata");
                Console.WriteLine(JsonSerializer.Serialize(new { pooled, type, denied = 4, extent = 1024 }));
            }
            finally
            {
                Call(local, "Release", address);
            }
        }
        if (((Array)Call(local, "CaptureWindow")!).Length != 0) throw new InvalidOperationException("leaked local span");
    }
}
return errors;
