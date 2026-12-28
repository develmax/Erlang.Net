using static Erlang.Term;
using static Erlang.Tests.TupleHeapNames;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using DebugFacet = Erlang.Tests.DebugSameHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static partial class TupleHeapChecks
{
    internal static async Task Sharing()
    {
        _ = Resource(AliasSource, AliasSourceDigest);
        var debug = Resource(DebugFacet.Prefix + DebugFacet.Beam, FacetDigest);
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.BeamWithRegistryImports(DebugFacet.Module, debug, [Guard.ErlangModule]),
            RuntimeModuleSelection.BeamWithRegistryImports(
                AliasModule,
                Resource(AliasImage, AliasImageDigest),
                [Guard.ErlangModule, DebugFacet.Module]
            )
        ]);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        string[] modes = [Direct, Dynamic, ApplyList];
        int[] sizes = [4, 16, 64, 127, 233, 256, 512];
        foreach (string mode in modes)
        {
            foreach (int size in sizes)
            {
                var row = Tuple(A(mode), I(size));
                await parent.InvokeAsync(async context =>
                {
                    var args = List(context.Self, I(size), A(mode));
                    var worker = await StartWorker(
                        context,
                        AliasModule,
                        A(AliasEntry),
                        args
                    );
                    await Expect(context, row, Tuple(A(AliasOk), I(size)));
                    await ExpectExit(context, row, worker);

                    return true;
                });
            }
        }
    }

    internal static async Task ApplyStack()
    {
        _ = Resource(StackSource, StackSourceDigest);
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.BeamWithRegistryImports(StackModule, Resource(StackImage, StackImageDigest), [Guard.ErlangModule])
        ]);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        var samples = runtime.ImportExternalTerm(Resource(StackSamples, StackSampleDigest)).Term;
        var cases = Cons.Items(samples).Cast<TupleTerm>().ToArray();
        if (cases.Length != StackRows)
            throw new InvalidDataException(Different);

        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var row in cases)
        {
            await parent.InvokeAsync(async context =>
            {
                var args = List(context.Self);
                if (!row.Items[0].Equals(A(Park)))
                    args = List(A(StackModule), A(Park), args);

                var worker = await StartWorker(
                    context,
                    StackModule,
                    row.Items[0],
                    args
                );
                var pid = (Pid)worker.Items[0];
                await Expect(context, row, A(Arena.Ready));
                var sizes = (TupleTerm)await Waiting(context, pid);
                Equal(row, row.Items[1], sizes.Items[2]);
                runtime.Send(pid, A(ResumeWorker));
                await Expect(context, row, A(Done));
                await ExpectExit(context, row, worker);

                return true;
            });
        }
    }
}
