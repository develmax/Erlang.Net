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
int PendingOld() => ((IEnumerable)Call(arena, "CaptureWindow")!).Cast<object>().Count(x => (string)Get(x, "Type") == "old_heap");
int LiveSpans() => ((Array)Call(arena, "CaptureWindow")!).Length;
foreach (bool shared in new[] { false, true })
{
    if (shared) Call(arena, "Activate", 65536UL);
    foreach (bool binary in new[] { false, true })
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actor = vm.Spawn(context =>
        {
            try
            {
                var heap = Get(context, "TermHeap506");
                using var frame = (IDisposable)Call(heap, "Enter")!;
                int slot = (int)Call(frame, "Reserve")!;
                Term original = binary ? new BitString(Enumerable.Range(0, 512).Select(i => (byte)i).ToArray()) : List(
                    I(0),
                    I(1),
                    I(2),
                    I(3)
                );
                var root = (Term)Call(
                    frame,
                    "AdoptGuestInto507",
                    slot,
                    original
                )!;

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
                var limit = new MapTerm(new Dictionary<Term, Term> { { A("size"), I(233) }, { A("kill"), A("false") }, { A("error_logger"), A("false") } });
                Call(context, "ChangeMaximumHeap", limit);
                Sweep(true, true);
                var sleep = Call(heap, "BeginHibernate", true)!;
                Call(heap, "EndHibernate", sleep);
                var origin = Get(heap, "CapacityWords");
                Call(
                    heap,
                    "CollectArena",
                    false,
                    ushort.MaxValue,
                    12UL,
                    1UL,
                    (0UL, 0, false)
                );
                var next = heap.GetType().GetProperty("MinimumHeapWords", Flags)!;
                var before = next.GetValue(heap);
                bool forced = false;
                string trace = "";
                try
                {
                    lock (Get(heap, "Gate"))
                    {
                        // Controlled test only. Request zero words to make the new
                        // slab constructor reject the young destination without
                        // exhausting the machine or changing the real host policy.
                        next.SetValue(heap, 0UL);
                        if (binary)
                        {
                            var type = heap.GetType().GetNestedType("BinaryHibernation", BindingFlags.NonPublic)!;
                            try
                            {
                                type.GetMethod("TryPromote", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [heap, 233UL, 12UL, true, 0UL]);
                            }
                            catch (TargetInvocationException ex)
                            {
                                ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                                throw;
                            }
                        }
                        else Call(
                            heap,
                            "TryPromoteCompactSource",
                            233UL,
                            12UL,
                            true
                        );
                    }
                }
                catch (ArgumentOutOfRangeException ex) when (ex.StackTrace!.Contains("AddSlab"))
                {
                    forced = true;
                    trace = ex.StackTrace!;
                }
                finally
                {
                    next.SetValue(heap, before);
                }
                bool same = ReferenceEquals(Call(frame, "Read", slot), root) && root.Equals(original);
                int stale = PendingOld();
                Console.WriteLine(JsonSerializer.Serialize(new { shared, binary, origin, forced, same, stale, trace }));
                Call(frame, "Clear", slot);
                Sweep(true);
                done.TrySetResult(forced && same && stale == 0);
            }
            catch (Exception ex)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { shared, binary, error = ex.GetType().Name, ex.Message, ex.StackTrace }));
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
Console.WriteLine($"Remaining spans {LiveSpans()} old {PendingOld()}");
if (LiveSpans() != 0) errors++;
return errors;
