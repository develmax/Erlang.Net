using System.Linq.Expressions;
using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsHeirDeferredChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime();
        await using var recipient = new RuntimeNodeFoundationHostActor(runtime);
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        _ = await observer.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            ErlangModuleNames.Module,
            SystemMonitorNames.Function,
            observer.Process.Pid,
            Term.List(Term.Tuple(Term.A(SystemMonitorNames.LongQueue), Term.Tuple(Term.I(1), Term.I(2))))
        ));
        await recipient.Invoke(c =>
        {
            var box = c.Mailbox;
            object gate = typeof(ProcessRuntime).GetField(EtsHeirHostNames.Gate, Members)!.GetValue(runtime)!;
            var property = typeof(Mailbox).GetProperty(EtsHeirHostNames.QueueChanged, Members)!;
            var original = (Action<int>?)property.GetValue(box);
            var counts = new List<int>();
            int released = 0;
            property.SetValue(box, (Action<int>)(count =>
   {
       counts.Add(count);
       original?.Invoke(count);
   }));
            object? admission = null;
            try
            {
                // Invoke real prepared queue kernel, not a fabricated node/count/owner setter.
                // Ownership publication is independently covered by the native AtomicQueue HOST.
                admission = EtsFoundationAccess.Invoke(
                    box,
                    EtsHeirHostNames.PrepareTransfer,
                    c,
                    Term.Tuple(Term.A(EtsHeirHostNames.Transfer), Term.I(EtsHeirHostNames.Value)),
                    observer.Process.Pid
                )!;
                lock (gate)
                {
                    EtsFoundationAccess.Invoke(admission, EtsHeirHostNames.Validate, box);
                    EtsFoundationAccess.Invoke(admission, EtsHeirHostNames.Track, c);
                    EtsFoundationAccess.Invoke(admission, EtsHeirHostNames.Commit, box);
                }
                Type type = typeof(ProcessRuntime).Assembly.GetType(EtsHeirHostNames.DeferredType, true)!;
                object deferred = Activator.CreateInstance(type, Term.I(EtsHeirHostNames.Value), false)!;
                Delegate prepare = Expression.Lambda(typeof(Func<>).MakeGenericType(type), Expression.Constant(deferred, type)).Compile();
                EtsFoundationAccess.Invoke(
                    box,
                    EtsHeirHostNames.SendDeferred,
                    prepare,
                    (Action)(() => released++),
                    null,
                    null
                );
                object claim = EtsFoundationAccess.Invoke(box, EtsHeirHostNames.ClaimDeferred)!;
                Delegate get = (Delegate)claim.GetType().GetProperty(EtsHeirHostNames.Prepare)!.GetValue(claim)!;
                Delegate complete = (Delegate)claim.GetType().GetProperty(EtsHeirHostNames.Complete)!.GetValue(claim)!;
                complete.DynamicInvoke(get.DynamicInvoke());
                EtsFoundationAccess.Require(counts.SequenceEqual(new[] { 1, 2 }) && released == 1 && box.Count == 2);
                EtsFoundationAccess.Invoke(admission, EtsHeirHostNames.Notify);
                admission = null;
                EtsFoundationAccess.Require(counts.SequenceEqual(new[] { 1, 2 }));
                object monitor = typeof(ProcessRuntime).GetProperty(EtsHeirHostNames.MonitorProperty, Members)!.GetValue(runtime)!;
                object eventGate = monitor.GetType().GetField(EtsHeirHostNames.MonitorGate, Members)!.GetValue(monitor)!;
                lock (eventGate) EtsFoundationAccess.Require(((HashSet<Pid>)monitor.GetType().GetField(EtsHeirHostNames.HighQueues, Members)!.GetValue(monitor)!).Contains(c.Self));
            }
            finally
            {
                try
                {
                    if (admission is not null) EtsFoundationAccess.Invoke(admission, EtsHeirHostNames.Notify);
                }
                finally
                {
                    property.SetValue(box, original);
                }
            }

            return true;
        });
    }
}
