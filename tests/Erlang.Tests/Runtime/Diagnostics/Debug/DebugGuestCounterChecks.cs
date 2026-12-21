using static Erlang.Tests.DebugGuestIdentityNames;
using static Erlang.Tests.DebugGuestIdentityChecks;

namespace Erlang.Tests;

internal static class DebugGuestCounterChecks
{
    internal static Task Run() => CountersCustodyChecks.Run(async fixture =>
    {
        using IDisposable producer = fixture.Lease(CountersCustodyNames.ProducerKind);
        await DebugSharingAccess.PrepareSourceRuntime(fixture.Runtime);
        await Prepare(fixture.Runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(fixture.Runtime);
        await actor.InvokeAsync(async context =>
        {
            Term yes = Term.A(ErlangBooleanAtoms.True);
            Term outcome = await fixture.Runtime.Modules.Call(
                context,
                GuestModule,
                CounterMethod,
                fixture.Reference
            );
            Require(outcome.Equals(Term.Tuple(yes, yes, yes)));
            var actual = (TupleTerm)Read(context, CounterKey);
            Require(Property(actual.Items[0], FunctionStorage) is not null);
            Require(HostRoots(fixture.Array) == 0);
            fixture.ReleaseProducer();
            producer.Dispose();
            CollectMajor(context);
            Require((bool)Property(fixture.Array, CountersCustodyNames.Allocated));
            Require(!((Task)Property(fixture.Array, CountersCustodyNames.Retired)).IsCompleted);
            Require(context.Dictionary.Remove(Term.A(CounterKey)));
            CollectMajor(context);

            return Nil.Value;
        });
        await ((Task)Property(fixture.Array, CountersCustodyNames.Retired)).WaitAsync(CountersMagicNames.Deadline);
        Require(HostRoots(fixture.Array) == 0 && !(bool)Property(fixture.Array, CountersCustodyNames.Allocated));
        GC.KeepAlive(fixture.Reference);
    });

    private static long HostRoots(object array)
    {
        lock (Field(array, CountersExportRollbackNames.ArrayGateField))
            return (long)Field(array, CountersExportRollbackNames.HostRootsField);
    }
}
