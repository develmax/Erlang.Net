using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsReplaceChecks
{
    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidOperationException(EtsReplaceTestNames.Failure);
    }

    private static void Install(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsReplace420.Register(runtime, runtime.Modules);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime runtime,
        ProcessContext context,
        string function,
        params Term[] arguments
    ) => runtime.Modules.Call(
        context,
        EtsReplaceTestNames.Module,
        function,
        arguments
    );

    private static Term Spec(Term key, Term guards) => Term.List(Term.Tuple(
        Term.Tuple(Term.A(EtsReplaceTestNames.Variable), Term.A(EtsReplaceTestNames.Wildcard)),
        guards,
        Term.List(Term.Tuple(Term.Tuple(key, Term.I(42))))
    ));

    private static async Task<Term> Create(ProcessRuntime runtime, RuntimeNodeFoundationHostActor actor) => await actor.InvokeAsync(async context => await Call(
        runtime,
        context,
        EtsReplaceTestNames.New,
        Term.A(EtsReplaceTestNames.Name),
        Term.List(Term.A(EtsReplaceTestNames.Named), Term.A(EtsReplaceTestNames.Public), Term.A(EtsReplaceTestNames.Ordered))
    ));

    internal static async Task Binding()
    {
        await using var runtime = new ProcessRuntime(1);
        Require(!runtime.Modules.HasExport(EtsReplaceTestNames.Module, EtsReplaceTestNames.Function, 2));
        RuntimeBootstrapEtsReplace420.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsReplace420.Register(runtime, runtime.Modules);
        Require(runtime.Modules.HasExport(EtsReplaceTestNames.Module, EtsReplaceTestNames.Function, 2) && runtime.Modules.SourceOwner(EtsReplaceTestNames.Module, EtsReplaceTestNames.Function, 2) is null);
        await using var foreign = new ProcessRuntime(1);
        bool rejected = false;
        try
        {
            RuntimeBootstrapEtsReplace420.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Require(rejected);
        await using var rollback = new ProcessRuntime(1);
        var expected = new InvalidOperationException(EtsReplaceTestNames.Failure);
        try
        {
            await rollback.InitializeModulesAsync(registry =>
            {
                RuntimeBootstrapEtsReplace420.Register(rollback, registry);
                throw expected;
            });
        }
        catch (InvalidOperationException seen) when (ReferenceEquals(seen, expected)) { }
        Require(!rollback.Modules.HasExport(EtsReplaceTestNames.Module, EtsReplaceTestNames.Function, 2));
    }

    internal static async Task Basics()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await Create(runtime, owner);
        await owner.InvokeAsync(async context =>
        {
            _ = await Call(
                runtime,
                context,
                EtsReplaceTestNames.Insert,
                table,
                Term.List(Term.Tuple(Term.I(1), Term.I(10)), Term.Tuple(Term.I(2), Term.I(20)))
            );
            bool rejected = false;
            try
            {
                _ = await Call(
                    runtime,
                    context,
                    EtsReplaceTestNames.Function,
                    table,
                    Spec(Term.I(99), Nil.Value)
                );
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(EtsReplaceTestNames.Badarg)))
            {
                rejected = true;
            }
            Require(rejected);
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(1)
            )).Equals(Term.List(Term.Tuple(Term.I(1), Term.I(10)))));
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(2)
            )).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(20)))));
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Function,
                table,
                Spec(Term.A(EtsReplaceTestNames.Variable), Nil.Value)
            )).Equals(Term.I(2)));
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(1)
            )).Equals(Term.List(Term.Tuple(Term.I(1), Term.I(42)))));

            return true;
        });
    }

    internal static async Task Mutable()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var writer = new RuntimeNodeFoundationHostActor(runtime);
        _ = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            EtsReplaceTestNames.Erlang,
            EtsReplaceTestNames.Flag,
            Term.A(EtsReplaceTestNames.Scheduler),
            Term.I(1)
        ));
        _ = await writer.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            EtsReplaceTestNames.Erlang,
            EtsReplaceTestNames.Flag,
            Term.A(EtsReplaceTestNames.Scheduler),
            Term.I(2)
        ));
        Term table = await Create(runtime, owner);
        object gate = typeof(ProcessRuntime).GetField(EtsReplaceTestNames.Gate, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        object storage = EtsFoundationAccess.Get(runtime);
        _ = await owner.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsReplaceTestNames.Insert,
            table,
            Term.List(Term.Tuple(Term.I(1), Term.I(10)), Term.Tuple(Term.I(2), Term.I(20)), Term.Tuple(Term.I(3), Term.I(30)))
        ));
        runtime.Modules.DeleteModule(EtsReplaceTestNames.Erlang);
        int calls = 0;
        runtime.Modules.Register(
            EtsReplaceTestNames.Erlang,
            EtsReplaceTestNames.IsInteger,
            1,
            (callbackContext, arguments) =>
        {
            Require(!Monitor.IsEntered(gate));
            if (Interlocked.Increment(ref calls) == 1)
            {
                Task operation;
                using (ExecutionContext.SuppressFlow()) operation = Task.Run(async () =>
          {
              _ = await writer.InvokeAsync(async context => await Call(
                  runtime,
                  context,
                  EtsReplaceTestNames.Insert,
                  table,
                  Term.Tuple(Term.I(1), Term.I(999))
              ));
          });
                operation.GetAwaiter().GetResult();
                Require((long)EtsFoundationAccess.Snapshot(storage)[3]! == 3);
            }

            return ValueTask.FromResult<Term>(Term.A(EtsReplaceTestNames.True));
        }
        );
        Term guards = Term.List(Term.Tuple(Term.A(EtsReplaceTestNames.IsInteger), Term.A(EtsReplaceTestNames.Variable)));
        Term count = await owner.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsReplaceTestNames.Function,
            table,
            Spec(Term.A(EtsReplaceTestNames.Variable), guards)
        ));
        Require(count.Equals(Term.I(2)) && calls == 3);
        await owner.InvokeAsync(async context =>
        {
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(1)
            )).Equals(Term.List(Term.Tuple(Term.I(1), Term.I(999)))));
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(2)
            )).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(42)))));
            Require((await Call(
                runtime,
                context,
                EtsReplaceTestNames.Lookup,
                table,
                Term.I(3)
            )).Equals(Term.List(Term.Tuple(Term.I(3), Term.I(42)))));

            return true;
        });
    }
}
