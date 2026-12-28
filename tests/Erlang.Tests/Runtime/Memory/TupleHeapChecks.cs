using System.Collections;
using System.Diagnostics;
using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.TupleHeapNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Hibernation = Erlang.Tests.ProcLibHibernateNames;

namespace Erlang.Tests;

internal static partial class TupleHeapChecks
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    internal static Task Placement() => Run(0, PlacementRows);

    internal static Task Recovery() => Run(PlacementRows, RecoveryRows);

    internal static Task Tail() => Run(PlacementRows + RecoveryRows, TailRows);

    private static byte[] Resource(string suffix, string expected)
    {
        var assembly = typeof(TupleHeapChecks).Assembly;
        string path = assembly.GetManifestResourceNames().Single(name => name.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(path)!;
        using var output = new MemoryStream();
        input.CopyTo(output);
        var bytes = output.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(Different);

        return bytes;
    }

    private static async Task Run(int offset, int count)
    {
        _ = Resource(Source, SourceDigest);
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.BeamWithRegistryImports(Module, Resource(Image, ImageDigest), [Guard.ErlangModule])
        ]);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        var samples = runtime.ImportExternalTerm(Resource(Samples, SampleDigest)).Term;
        var cases = Cons.Items(samples).Cast<TupleTerm>().ToArray();
        if (cases.Length != TotalRows)
            throw new InvalidDataException(Different);

        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var row in cases.Skip(offset).Take(count))
            await parent.InvokeAsync(context => Inspect(context, row));
    }

    private static void Equal(Term row, Term expected, Term actual)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Different} {row} {expected} {actual}");
    }

    private static async Task<TupleTerm> StartWorker(
        ProcessContext context,
        string module,
        Term function,
        Term args
    )
    {
        var options = List(A(Guard.MonitorTag), Tuple(A(Minimum), I(FirstHeap)));

        return (TupleTerm)await context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            Guard.SpawnOpt,
            A(module),
            function,
            args,
            options
        );
    }

    private static async Task Expect(ProcessContext context, Term row, Term message)
    {
        var received = await context.ReceiveAsync<Term>(item => item, Deadline) ?? throw new TimeoutException(Different);
        Equal(row, message, received);
    }

    private static Task ExpectExit(ProcessContext context, Term row, TupleTerm handle)
        => Expect(context, row, Tuple(
            A(Down),
            handle.Items[1],
            A(Guard.Process),
            handle.Items[0],
            A(Guard.Normal)
        ));

    private static async Task<bool> Inspect(ProcessContext context, TupleTerm row)
    {
        var runtime = context.Runtime;
        var args = List(context.Self, row.Items[1]);
        var handle = await StartWorker(
            context,
            Module,
            row.Items[0],
            args
        );
        var pid = (Pid)handle.Items[0];
        await Expect(context, row, A(Arena.Ready));
        var expected = (TupleTerm)row.Items[2];
        await CheckStorage(
            context,
            row,
            pid,
            expected
        );
        runtime.Send(pid, A(ResumeWorker));
        await Expect(context, row, A(Done));
        await ExpectExit(context, row, handle);

        return true;
    }

    private static async Task CheckStorage(
        ProcessContext context,
        TupleTerm row,
        Pid pid,
        TupleTerm expected,
        TupleTerm? generations = null
    )
    {
        var runtime = context.Runtime;
        Equal(row, expected, await Waiting(context, pid));

        // Cross-check the actual storage of the blocked worker. It has no
        // messages pending and heap_size excludes the BIF fragments.
        ProcessContext worker;
        lock (Field(runtime, Budget.RuntimeGate)!)
            worker = (ProcessContext)((IDictionary)Field(runtime, Budget.Processes)!)[pid]!;
        var heap = worker.TermHeap506;
        lock (heap.Gate)
        {
            if (generations is null)
                Equal(row, expected.Items[0], I(heap.CapacityWords - heap.BifFragmentCapacity));
            else
            {
                long young = heap.YoungCapacityWords;
                long fragments = heap.BifFragmentCapacity;
                var usage = heap.AllocationSnapshot(excludeLocations: true);
                Equal(row, expected.Items[0], I(young));
                Equal(row, generations, Tuple(I(heap.CapacityWords - young - fragments), I(usage.OldAllocationWords), I(fragments)));
            }
            Equal(row, expected.Items[1], I(heap.CapacityWords));
        }
    }

    private static async Task<Term> Waiting(ProcessContext parent, Pid pid)
    {
        var keys = List(
            A(Hibernation.Status),
            A(Arena.HeapSize),
            A(Arena.Total),
            A(Arena.StackSize)
        );
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < Deadline)
        {
            var info = await parent.Runtime.Modules.Call(
                parent,
                Guard.ErlangModule,
                Guard.ProcessInfo,
                pid,
                keys
            );
            var data = Cons.Items(info).Cast<TupleTerm>().Select(pair => pair.Items[1]).ToArray();
            if (data[0].Equals(A(Guard.Waiting)))
                return Tuple(data[1], data[2], data[3]);
            await Task.Delay(1);
        }

        throw new TimeoutException(Different);
    }
}
