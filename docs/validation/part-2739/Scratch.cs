using System.Reflection;
using Erlang;

const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
var heap = typeof(ProcessRuntime).Assembly.GetType("Erlang.ProcessTermHeap", true)!;
var type = heap.GetNestedType("CollectionScratch", BindingFlags.NonPublic)!;
IDisposable Rent() => (IDisposable)type.GetMethod("Rent", flags)!.Invoke(null, [100])!;
object Get(object lease, string property) => type.GetProperty(property, flags)!.GetValue(lease)!;
void Check(bool condition)
{
    if (!condition) throw new InvalidOperationException("Scratch isolation failed");
}

var outer = Rent();
var seen = (HashSet<Term>)Get(outer, "Seen");
var marked = (HashSet<long>)Get(outer, "Marked");
var moves = (System.Collections.IList)Get(outer, "Moves");
seen.Add(Term.Tuple(Term.I(123)));
marked.Add(73);
moves.Add(Activator.CreateInstance(moves.GetType().GetGenericArguments()[0]));
using (var nested = Rent())
{
    Check(!ReferenceEquals(outer, nested));
    Check(((HashSet<Term>)Get(nested, "Seen")).Count == 0);
}
Check(seen.Count == 1 && marked.Contains(73) && moves.Count == 1);
outer.Dispose();
Check(seen.Count == 0 && marked.Count == 0 && moves.Count == 0);

object other = null!;
var thread = new Thread(() =>
{
    using var lease = Rent();
    other = lease;
});
thread.Start();
thread.Join();
Check(!ReferenceEquals(outer, other));
try
{
    using var reused = Rent();
    Check(ReferenceEquals(reused, outer));
    seen.Add(Term.Tuple(Term.I(42)));
    throw new OperationCanceledException();
}
catch (OperationCanceledException)
{
    Check(seen.Count == 0);
}
using (var large = Rent())
{
    Check(ReferenceEquals(large, outer));
    marked.EnsureCapacity(50000);
}
using var next = Rent();
Check(!ReferenceEquals(outer, next));
Console.WriteLine("Nested, cross-thread, cleanup, cancellation, reuse and capacity checks passed");
