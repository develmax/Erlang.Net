using static Erlang.Term;
using static Erlang.Tests.TupleHeapNames;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static partial class TupleHeapChecks
{
    internal static Task Limits()
    {
        _ = Resource(Source, SourceDigest);

        return RunLimits(
            Module,
            Resource(Image, ImageDigest),
            Resource(LimitSamples, LimitDigest),
            LimitRows
        );
    }

    internal static Task MatureLimits()
    {
        _ = Resource(MatureSource, MatureSourceDigest);

        return RunLimits(
            MatureModule,
            Resource(MatureImage, MatureImageDigest),
            Resource(MatureSamples, MatureSampleDigest),
            MatureRows
        );
    }

    private static async Task RunLimits(
        string module,
        byte[] image,
        byte[] fixture,
        int count
    )
    {
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.BeamWithRegistryImports(module, image, [Guard.ErlangModule])
        ]);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        var samples = runtime.ImportExternalTerm(fixture).Term;
        var cases = Cons.Items(samples).Cast<TupleTerm>().ToArray();
        if (cases.Length != count)
            throw new InvalidDataException(Different);

        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var row in cases)
            await parent.InvokeAsync(context => InspectLimit(context, row, module));
    }

    private static async Task<bool> InspectLimit(ProcessContext context, TupleTerm row, string module)
    {
        // OTP records the exact spawn options and either the observed
        // heap, total and stack or an early monitored exit.
        var worker = (TupleTerm)await context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            Guard.SpawnOpt,
            A(module),
            row.Items[0],
            List(context.Self, row.Items[1]),
            row.Items[4]
        );
        var pid = (Pid)worker.Items[0];
        var outcome = row.Items[5];
        if (outcome.Equals(A(Arena.Killed)))
        {
            await Expect(context, row, Tuple(
                A(Down),
                worker.Items[1],
                A(Guard.Process),
                pid,
                outcome
            ));

            return true;
        }

        await Expect(context, row, A(Arena.Ready));
        TupleTerm? sample = module == MatureModule ? (TupleTerm)row.Items[6] : null;
        if (sample is not null)
            await CheckStorage(
                context,
                row,
                pid,
                (TupleTerm)sample.Items[0],
                (TupleTerm)sample.Items[1]
            );
        // Some workers reach the receive loop, then cross the budget while
        // processing the check message. Do not accept a premature death.
        if (outcome.Equals(Tuple(A(AfterReady), A(Arena.Killed))))
        {
            if (sample is null) _ = await Waiting(context, pid);
            context.Runtime.Send(pid, A(ResumeWorker));
            await Expect(context, row, Tuple(
                A(Down),
                worker.Items[1],
                A(Guard.Process),
                pid,
                A(Arena.Killed)
            ));

            return true;
        }
        if (sample is null)
            await CheckStorage(
                context,
                row,
                pid,
                (TupleTerm)outcome
            );
        else Equal(row, outcome, sample.Items[0]);
        context.Runtime.Send(pid, A(ResumeWorker));
        await Expect(context, row, A(Done));
        await ExpectExit(context, row, worker);

        return true;
    }
}
