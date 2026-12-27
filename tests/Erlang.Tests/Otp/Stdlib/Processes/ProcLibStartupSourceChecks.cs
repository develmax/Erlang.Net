using static Erlang.Term;
using static Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static class ProcLibStartupSourceChecks
{
    internal static async Task Run()
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(ErlangModule),
            RuntimeModuleSelection.Managed(ListsModule),
            RuntimeModuleSelection.Managed(ProcLib)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
        runtime.Modules.Register(
            WorkerModule,
            Worker,
            1,
            WaitForRelease
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await runtime.Modules.Call(
                context,
                ErlangModule,
                ProcessFlag,
                A(TrapExit),
                A(ErlangBooleanAtoms.True)
            );
            foreach (var function in new[] { Start, StartLink, StartMonitor })
                foreach (int arity in new[] { 4, 5 })
                    await InvalidTimeout(context, function, arity);

            await runtime.Modules.Call(
                context,
                ErlangModule,
                Put,
                A(Ancestors),
                List(context.Self)
            );
            foreach (var (kind, line) in new[]
            {
                (ErlangExceptionClasses.Error, 739),
                (ErlangExceptionClasses.Exit, 741),
                (ErlangExceptionClasses.Throw, 743)
            })
            {
                var returned = A(Declined);
                var exception = Tuple(A(kind), A(Extra));
                foreach (Term[] args in new Term[][] { [returned, exception], [context.Self, returned, exception] })
                {
                    await FailureAt(
                        context,
                        InitFail,
                        args,
                        kind,
                        A(Extra),
                        Frame(InitFail, 3, line)
                    );
                    // The real nack must arrive before init_fail raises.
                    var expected = Tuple(A(ProcLibStartupWaitHostNames.Nack), context.Self, returned);
                    if (!expected.Equals(await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero)))
                        throw new InvalidOperationException(StartupTest);
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async ValueTask<Term> WaitForRelease(ProcessContext context, IReadOnlyList<Term> args)
    {
        context.Runtime.Send((Pid)args[0], Tuple(A(Waiting), context.Self));
        if (!A(Release).Equals(await Receive(context)))
            throw new InvalidOperationException(StartupTest);

        return A(Normal);
    }

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(value => value, TimeSpan.FromSeconds(10))
            ?? throw new TimeoutException(StartupTest);

    private static async Task InvalidTimeout(ProcessContext context, string function, int arity)
    {
        bool keep = function == StartMonitor;
        Term[] args = [A(WorkerModule), A(Worker), List(context.Self), A(ProcLibStartupWaitHostNames.InvalidTimeout), Nil.Value];
        await FailureAt(
            context,
            function,
            args[..arity],
            ErlangExceptionClasses.Error,
            A(ErlangErrorReasons.TimeoutValue),
            Frame(keep ? SyncStartMonitor : SyncStart, 2, keep ? 588 : 441)
        );
        if (await Receive(context) is not TupleTerm { Items: [Atom { Name: Waiting }, Pid pid] })
            throw new InvalidOperationException(StartupTest);

        // A timeout_value exception leaves the child's monitor installed.
        var monitorKey = A(ProcLibStartupWaitHostNames.Monitors);
        var expected = Tuple(monitorKey, List(Tuple(A(Process), pid)));
        var actual = await context.Runtime.Modules.Call(
            context,
            ErlangModule,
            ProcessInfo,
            context.Self,
            monitorKey
        );
        if (!expected.Equals(actual)) throw new InvalidOperationException(StartupTest);
        context.Runtime.Send(pid, A(Release));
        bool linked = function == StartLink, exited = false, down = false;
        for (int i = 0; i < (linked ? 2 : 1); i++)
        {
            var message = await Receive(context);
            if (message.Equals(Tuple(A(LinkedExit), pid, A(Normal)))) exited = true;
            else if (message is TupleTerm { Items: [Atom { Name: ProcLibStartupWaitHostNames.Down }, ReferenceTerm, Atom { Name: Process }, Pid source, Atom { Name: Normal }] } && source.Equals(pid))
                down = true;
            else throw new InvalidOperationException(StartupTest);
        }
        if (!down || exited != linked || await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero) is not null)
            throw new InvalidOperationException(StartupTest);
    }

    private static Term Frame(string function, int arity, int line)
        => List(Tuple(
            A(ProcLib),
            A(function),
            I(arity),
            List(Tuple(A(FileKey), String(Source)), Tuple(A(LineKey), I(line)))
        ));

    private static async Task FailureAt(
        ProcessContext context,
        string function,
        Term[] args,
        string kind,
        Term reason,
        Term expected
    )
    {
        try
        {
            await context.Runtime.Modules.Call(
                context,
                ProcLib,
                function,
                args
            );
        }
        catch (ErlangException error)
        {
            if (error.ExceptionClass == kind && reason.Equals(error.Reason) && expected.Equals(error.StackTraceTerm)) return;
            throw new InvalidOperationException($"{StartupTest} {function}/{args.Length} {error.ExceptionClass} {error.Reason} {error.StackTraceTerm}", error);
        }
        throw new InvalidOperationException($"{StartupTest} {function}/{args.Length}");
    }
}
