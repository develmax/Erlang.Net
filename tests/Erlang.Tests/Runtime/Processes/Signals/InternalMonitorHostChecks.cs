using Erlang;
namespace Erlang.Tests;

internal static class InternalMonitorHostChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(runtime, registry));
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(foreign, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        Term strong = await InternalTraceHostAccess.Create(actor, Term.A(InternalMonitorHostNames.Undefined));
        Term foreignStrong = await InternalTraceHostAccess.Create(other, Term.A(InternalMonitorHostNames.Undefined));
        Term weak = ((TupleTerm)strong).Items[1];
        await actor.InvokeAsync(async context =>
        {
            var read = InternalProcessHostAccess.Body(runtime, InternalMonitorHostNames.Monitor, 1);
            var change = InternalProcessHostAccess.Body(runtime, InternalMonitorHostNames.Monitor, 3);
            foreach (Term descriptor in new[] { strong, weak })
            {
                bool readUnsupported = false, changeUnsupported = false;
                try
                {
                    await read(context, new Term[] { descriptor });
                }
                catch (NotSupportedException)
                {
                    readUnsupported = true;
                }
                try
                {
                    await change(context, new Term[] { descriptor, Term.A(InternalMonitorHostNames.Undefined), Nil.Value });
                }
                catch (NotSupportedException)
                {
                    changeUnsupported = true;
                }
                InternalProcessHostAccess.Require(readUnsupported && changeUnsupported);
            }
            foreach (Term descriptor in new Term[] { runtime.MakeReference(), Term.Tuple(Term.A(InternalMonitorHostNames.Bad), Term.I(0)), foreignStrong })
                await BadArgument(context, read, descriptor);
            InternalProcessHostAccess.Require((await read(context, new Term[] { Term.A(InternalMonitorHostNames.Legacy) })).Equals(Term.A(InternalMonitorHostNames.Undefined)));

            return true;
        });
        await InternalTraceHostAccess.Call(actor, InternalMonitorHostNames.Destroy, strong);
        await actor.InvokeAsync(async context =>
        {
            var read = InternalProcessHostAccess.Body(runtime, InternalMonitorHostNames.Monitor, 1);
            await BadArgument(context, read, strong);
            await BadArgument(context, read, weak);

            return true;
        });
    }

    private static async Task BadArgument(ProcessContext context, ErlangFunction body, Term descriptor)
    {
        bool bad = false;
        try
        {
            await body(context, new Term[] { descriptor });
        }
        catch (ErlangException error)
        {
            bad = error.Reason.Equals(Term.A(InternalMonitorHostNames.BadArgument));
        }
        InternalProcessHostAccess.Require(bad);
    }
}
