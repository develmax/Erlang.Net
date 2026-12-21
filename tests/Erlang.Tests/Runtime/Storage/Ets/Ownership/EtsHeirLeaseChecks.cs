using System.Collections;
using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsHeirLeaseChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static async Task Run()
    {
        foreach (bool clear in new[] { true, false })
        {
            var runtime = new ProcessRuntime();
            object storage = EtsFoundationAccess.Get(runtime);
            RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
            RuntimeBootstrapEtsHeir419.Register(runtime, runtime.Modules);
            var owner = new RuntimeNodeFoundationHostActor(runtime);
            var heir = new RuntimeNodeFoundationHostActor(runtime);
            IDisposable? lease = null;
            try
            {
                Term gift = Term.Tuple(Term.A(EtsHeirHostNames.Data), Term.List(Term.I(EtsHeirHostNames.Value)));
                Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                    c,
                    EtsHeirHostNames.Ets,
                    EtsHeirHostNames.New,
                    new Term[] { Term.A(EtsHeirHostNames.Table), Nil.Value }
                ));
                _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                    c,
                    EtsHeirHostNames.Ets,
                    EtsHeirHostNames.Setopts,
                    new Term[] { table, Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid, gift) }
                ));
                object gate = typeof(ProcessRuntime).GetField(EtsHeirHostNames.Gate, Members)!.GetValue(runtime)!;
                lock (gate)
                {
                    var tables = (IDictionary)storage.GetType().GetField(EtsHeirHostNames.TablesField, Members)!.GetValue(storage)!;
                    EtsFoundationAccess.Require(tables.Count == 1);
                    foreach (object actual in tables.Values)
                    {
                        object policy = actual.GetType().GetProperty(EtsHeirHostNames.HeirProperty, Members)!.GetValue(actual)!;
                        object data = policy.GetType().GetProperty(EtsHeirHostNames.DataProperty, Members)!.GetValue(policy)!;
                        lease = (IDisposable)EtsFoundationAccess.Invoke(data, EtsHeirHostNames.AcquireMethod)!;
                    }
                }
                if (clear)
                    _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                        c,
                        EtsHeirHostNames.Ets,
                        EtsHeirHostNames.Setopts,
                        new Term[] { table, Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsHeirHostNames.None)) }
                    ));
                // Actual logical Close releases table ownership but cannot revoke an admitted read lease.
                await runtime.DisposeAsync();
                EtsFoundationAccess.Require((long)EtsFoundationAccess.Snapshot(storage)[3]! == 1);
                Term materialized = (Term)EtsFoundationAccess.Invoke(lease!, EtsFoundationNames.Materialize, CancellationToken.None)!;
                EtsFoundationAccess.Require(materialized.Equals(Term.Tuple(gift)) && !ReferenceEquals(((TupleTerm)materialized).Items[0], gift));
                lease!.Dispose();
                lease = null;
                EtsFoundationAccess.Empty(storage, true);
            }
            finally
            {
                List<Exception> failures = new();
                try
                {
                    lease?.Dispose();
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
                try
                {
                    await owner.DisposeAsync();
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
                try
                {
                    await heir.DisposeAsync();
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
                try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
                if (failures.Count != 0) throw new AggregateException(failures);
            }
        }
    }
}
