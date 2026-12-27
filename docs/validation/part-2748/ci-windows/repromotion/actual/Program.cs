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
foreach (string call in new[] { "HibernateInPlace", "HibernateUntilMessage" })
    foreach (bool shared in new[] { false, true })
    {
        if (shared) Call(arena, "Activate", 65536UL);
        foreach (int retained in new[] { 3, 4, 5, 6 })
        {
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
            var actor = vm.Spawn(async context =>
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
                            call,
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
                    Call(context, "ChangeMaximumHeap", limit);
                    bool direct = call == "HibernateInPlace";
                    var transfer = (ProcessHibernateTransfer)Activator.CreateInstance(
                        typeof(ProcessHibernateTransfer),
                        Flags,
                        null,
                        ["dummy", "wake", Array.Empty<Term>(), false],
                        null
                    )!;
                    object pending = direct ? Call(vm, call, context)! : Call(
                        vm,
                        call,
                        context,
                        transfer
                    )!;
                    string marker = direct ? "WaitingForHibernateInstruction" : "WaitingForHibernateTransfer";
                    if (!(bool)Get(context, marker)) throw new InvalidOperationException("did not sleep");
                    Observe("asleep");
                    ready.TrySetResult(context);
                    if (direct) await (ValueTask<Term>)pending;
                    else await (ValueTask<IReadOnlyList<Term>>)pending;
                    if ((bool)Get(context, marker)) throw new InvalidOperationException("did not resume");
                    Term? got = await context.ReceiveAsync<Term>(v => v, TimeSpan.FromSeconds(4));
                    if (!A("wake").Equals(got)) throw new InvalidOperationException("no wake");
                    Console.WriteLine("minor " + Call(
                        context,
                        "PlanCollection",
                        false,
                        0UL
                    ));
                    Sweep(false);
                    Observe("resumed");
                    if (!ReferenceEquals(Call(frame, "Read", slot), root) || !root.Equals(original))
                        throw new InvalidOperationException("alias");
                    Call(frame, "Clear", slot);
                    Sweep(true);
                    Observe("cleared");
                    done.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { call, shared, retained, error = ex.GetType().Name, ex.Message, ex.StackTrace }));
                    done.TrySetResult(false);
                }

                return Nil.Value;
            });
            if (await Task.WhenAny(ready.Task, done.Task).WaitAsync(TimeSpan.FromSeconds(15)) == ready.Task)
                vm.Send(actor.Pid, A("wake"));
            if (!await done.Task.WaitAsync(TimeSpan.FromSeconds(12))) errors++;
            var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(12));
            if (!reason.Equals(A("normal"))) throw new InvalidOperationException(reason.ToString());
        }
    }
vm.AssertManagedOnly();
return errors;
