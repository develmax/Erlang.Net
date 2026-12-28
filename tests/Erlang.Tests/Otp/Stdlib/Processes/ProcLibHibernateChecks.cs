using System.Diagnostics;
using Erlang.Differential;
using static Erlang.Term;
using static Erlang.Tests.ProcLibGuardNames;
using static Erlang.Tests.ProcLibHibernateNames;

namespace Erlang.Tests;

internal static class ProcLibHibernateChecks
{
    internal static async Task Run()
    {
        using var guest = GeneratedModuleCompiler.Compile(Original, GuestFile);
        // The generated source fixture installs the normal mixed composition
        // itself. proc_lib comes from its managed process registration.
        await using var runtime = new ProcessRuntime(1);
        guest.Definition.Register(runtime.Modules);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var timeout = TimeSpan.FromSeconds(10);

            ValueTask<Term> Call(string function, params Term[] args) => runtime.Modules.Call(
                context,
                ErlangModule,
                function,
                args
            );
            var fun = await Call(
                MakeFun,
                A(Guest),
                A(Sleep),
                I(0)
            );
            // The outer init_p/3 entry is managed. The source guest invoked by
            // it borrows a list that would expire before the scheduler waits.
            var result = (TupleTerm)await Call(
                SpawnMonitor,
                A(ProcLib),
                A(InitP),
                List(context.Self, Nil.Value, fun)
            );
            var pid = (Pid)result.Items[0];
            var reference = (ReferenceTerm)result.Items[1];
            var value = Tuple(context.Self, await Call(MakeRef), List(I(1), I(2), I(3)));
            runtime.Send(pid, Tuple(A(Hold), value));
            var keys = List(A(Status), A(Current));
            var waiting = List(Tuple(A(Status), A(Waiting)),
                Tuple(A(Current), Tuple(A(ErlangModule), A(Hibernate), I(3))));
            var watch = Stopwatch.StartNew();
            while (true)
            {
                var observed = await Call(ProcessInfo, pid, keys);
                if (observed.Equals(waiting)) break;
                if (observed.Equals(A(Undefined)))
                    throw new InvalidOperationException($"{ProcLibHibernateNames.Failure} {await Receive()}");
                if (watch.Elapsed > timeout) throw new TimeoutException(ProcLibHibernateNames.Failure);
                await Task.Delay(1);
            }
            runtime.Send(pid, Tuple(A(Resume), context.Self));
            Require(Tuple(A(Resumed), pid, value), await Receive());
            Require(Tuple(
                A(ProcLibStartupWaitHostNames.Down),
                reference,
                A(ProcLibGuardNames.Process),
                pid,
                A(Normal)
            ), await Receive());

            return true;

            async Task<Term> Receive() => await context.ReceiveAsync<Term>(message => message, timeout)
                ?? throw new TimeoutException(ProcLibHibernateNames.Failure);
        });
    }

    private static void Require(Term expected, Term actual)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{ProcLibHibernateNames.Failure} {expected} {actual}");
    }
}
