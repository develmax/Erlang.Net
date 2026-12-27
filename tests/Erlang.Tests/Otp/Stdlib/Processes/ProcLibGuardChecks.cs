using static Erlang.Term;
using static Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static class ProcLibGuardChecks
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
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            // Function heads and validation macro expansion lines are distinct in OTP 29.2.1.
            foreach (var (function, firstArity, lines) in new (string, int, int[])[]
            {
                (Spawn, 1, [151, 192, 162, 207]),
                (SpawnLink, 1, [171, 217, 182, 233]),
                (SpawnOpt, 2, [243, 254, 266, 283]),
                (InitP, 3, [312]),
                (InitP, 5, [326]),
                (Hibernate, 3, [306]),
                (WakeUp, 3, [342]),
                (Start, 3, [378, 389, 434]),
                (StartLink, 3, [464, 475, 511]),
                (StartMonitor, 3, [526, 539, 575])
            })
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var args = Enumerable.Range(1, firstArity + i).Select(n => (Term)I(n)).ToArray();
                    await Check(
                        context,
                        function,
                        args,
                        A(FunctionClause),
                        Cons.From(args),
                        lines[i]
                    );
                }
            }
            foreach (var (function, line) in new[] { (Start, 435), (StartLink, 512), (StartMonitor, 578) })
            {
                var malformed = Tuple(A(MonitorTag), Nil.Value, A(Extra));
                Term[] args = [A(ErlangModule), A(Spawn), Nil.Value, I(0), List(malformed)];
                await Check(
                    context,
                    function,
                    args,
                    Tuple(A(CaseClause), malformed),
                    I(5),
                    line
                );
            }

            var missing = Tuple(A(ErlangErrorReasons.BadMatch), A(Undefined));
            await Check(
                context,
                InitAck,
                [A(Declined)],
                missing,
                I(1),
                687
            );
            await Check(
                context,
                InitFail,
                [A(Declined), Nil.Value],
                missing,
                I(2),
                757
            );

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Check(
        ProcessContext context,
        string function,
        Term[] args,
        Term reason,
        Term frameArgs,
        int line
    )
    {
        var location = List(Tuple(A(FileKey), String(Source)), Tuple(A(LineKey), I(line)));
        var stack = List(Tuple(
            A(ProcLib),
            A(function),
            frameArgs,
            location
        ));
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
            if (error.ExceptionClass == ErlangExceptionClasses.Error && reason.Equals(error.Reason) && stack.Equals(error.StackTraceTerm)) return;
            throw new InvalidOperationException($"{Failure} {function}/{args.Length} {error.ExceptionClass} {error.Reason} {error.StackTraceTerm}", error);
        }
        throw new InvalidOperationException($"{Failure} {function}/{args.Length}");
    }
}
