using System.Numerics;
using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.ListSequenceNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static class ListSequenceChecks
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly BigInteger Big = BigInteger.One << Magnitude;

    private static Task<ProcessRuntime> Create(bool managedOnly, string subject = Module)
    {
        string[] managed = [Guard.ErlangModule, Guard.ListsModule, Collector.Module];
        var modules = managed.Select(name => RuntimeModuleSelection.Managed(name)).ToList();
        if (!managedOnly)
        {
            bool sites = subject == SitesModule;
            _ = sites ? Resource(SitesSource, SitesSourceDigest) : Resource(Source, SourceDigest);
            var image = sites ? Resource(SitesImage, SitesImageDigest) : Resource(Image, ImageDigest);
            modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(subject, image, managed));
        }
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = managedOnly,
            DirtyCpuSchedulerCount = 1,
            DirtyIoSchedulerCount = 1
        };

        return ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), options, CancellationToken.None);
    }

    private static byte[] Resource(string suffix, string digest)
    {
        var assembly = typeof(ListSequenceChecks).Assembly;
        string path = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(path)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != digest)
            throw new InvalidOperationException(Failure);

        return bytes;
    }

    private static ValueTask<Term> Sequence(ProcessContext context, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            Guard.ListsModule,
            Function,
            arguments
        );

    private static void Equal(Term expected, Term actual)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Failure} {expected} {actual}");
    }

    internal static async Task Strict()
    {
        await using var runtime = await Create(true);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Equal(Nil.Value, await Sequence(context, I(2), I(1)));
            Equal(List(I(1), I(2), I(3)), await Sequence(context, I(1), I(3)));
            Equal(List(I(3)), await Sequence(
                context,
                I(3),
                I(3),
                I(0)
            ));
            Equal(List(
                I(8),
                I(5),
                I(2),
                I(-1)
            ), await Sequence(
                context,
                I(8),
                I(-2),
                I(-3)
            ));
            Equal(List(new Integer(-Big), I(0), new Integer(Big)), await Sequence(
                context,
                new Integer(-Big),
                new Integer(Big),
                new Integer(Big)
            ));
            await Invalid(context, I(4), I(2));
            await Invalid(context, new FloatTerm(1.0), I(2));
            await Invalid(
                context,
                I(1),
                I(2),
                I(0)
            );
            await Invalid(
                context,
                I(1),
                I(3),
                I(-1)
            );
            await Invalid(
                context,
                I(1),
                I(2),
                A(Guard.Worker)
            );

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Invalid(ProcessContext context, params Term[] arguments)
    {
        try
        {
            await Sequence(context, arguments);
        }
        catch (ErlangException error)
        {
            bool pair = arguments.Length == 2;
            Equal(A(pair ? Guard.FunctionClause : Collector.BadArgument), error.Reason);
            Term file = Tuple(A(Guard.FileKey), Term.String(ListsFile));
            Term line = Tuple(A(Guard.LineKey), I(pair ? 478 : 541));
            Term info = Tuple(A(ErrorInfo), new MapTerm([new(A(ModuleKey), A(Formatter))]));
            Equal(
                Tuple(
                    A(Guard.ListsModule),
                    A(Function),
                    List(arguments),
                    pair ? List(file, line) : List(file, line, info)
                ),
                ((Cons)error.StackTraceTerm).Head
            );

            return;
        }
        throw new InvalidOperationException(Failure);
    }

    internal static async Task ManagedHeap()
    {
        await using var runtime = await Create(true);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var detached = new TaskCompletionSource<(Term Ordinary, Term Large, long Collections)>(TaskCreationOptions.RunContinuationsAsynchronously);
        runtime.Modules.Register(
            Worker,
            Guard.Worker,
            0,
            async (context, _) =>
            {
                var heap = Property(context, Collector.Heap);
                long before = Collections(heap);
                var large = await Sequence(
                    context,
                    new Integer(Big),
                    new Integer(-Big),
                    new Integer(-Big)
                );
                var ordinary = await Sequence(context, I(1), I(1024));
                detached.SetResult((ordinary, large, Collections(heap) - before));

                return Nil.Value;
            }
        );
        // A plain host callback building the same portable value cannot
        // acquire process heap authority from its signature or arguments.
        runtime.Modules.Register(
            Worker,
            Portable,
            2,
            (_, _) => ValueTask.FromResult(Cons.From(Enumerable.Range(1, LongSequence).Select(value => (Term)I(value))))
        );
        await actor.InvokeAsync(async caller =>
        {
            var maximum = new MapTerm([
                new(A(Budget.Size), I(MaximumHeap)), new(A(Budget.Logger), A(Budget.False)), new(A(Arena.Kill), A(Collector.True))
            ]);
            var bounded = List(A(Guard.MonitorTag), Tuple(A(Budget.Maximum), maximum));
            var args = List(I(1), I(LongSequence));
            await Monitor(
                caller,
                Worker,
                Guard.Worker,
                Nil.Value,
                List(A(Guard.MonitorTag)),
                Guard.Normal
            );
            await Monitor(
                caller,
                Worker,
                Portable,
                args,
                bounded,
                Guard.Normal
            );
            await Monitor(
                caller,
                Guard.ListsModule,
                Function,
                args,
                bounded,
                Arena.Killed
            );

            return true;
        });
        var result = await detached.Task.WaitAsync(Deadline);
        if (result.Collections <= 0 || Property(result.Ordinary, OwnedList) is not null || Property(result.Large, OwnedList) is not null ||
            Cons.Items(result.Large).Any(item => Property(item, OwnedInteger) is not null))
            throw new InvalidOperationException(Failure);
        Equal(Cons.From(Enumerable.Range(1, 1024).Select(value => (Term)I(value))), result.Ordinary);
        Equal(List(new Integer(Big), I(0), new Integer(-Big)), result.Large);
        runtime.AssertManagedOnly();
    }

    private static long Collections(object heap)
        => (long)Property(Property(heap, Collector.GenerationSnapshot), Collector.CompletedCollections);

    private static async Task Monitor(
        ProcessContext context,
        string module,
        string function,
        Term args,
        Term options,
        string reason
    )
    {
        var pair = (TupleTerm)await context.Runtime.Modules.Call(
            context,
            Guard.ErlangModule,
            Guard.SpawnOpt,
            A(module),
            A(function),
            args,
            options
        );
        var answer = await context.ReceiveAsync<Term>(item => item, Deadline) ?? throw new TimeoutException(Failure);
        Equal(Tuple(
            A(ProcLibStartupWaitHostNames.Down),
            pair.Items[1],
            A(Guard.Process),
            pair.Items[0],
            A(reason)
        ), answer);
    }

    internal static Task GenerationsFromBeam() => Connected(Generations);

    internal static Task BoundariesFromBeam() => Connected(Boundaries);

    internal static Task SitesFromBeam() => Connected(SourceChecks, SitesModule);

    private static async Task Connected((string Name, string Digest)[] cases, string subject = Module)
    {
        await using var runtime = await Create(false, subject);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        if (runtime.LibrarySelection.Modules.Single(module => module.Module == Guard.ListsModule).Backend != RuntimeModuleBackend.Managed ||
            runtime.LibrarySelection.Modules.Single(module => module.Module == subject).Backend != RuntimeModuleBackend.Beam)
            throw new InvalidOperationException(Failure);
        foreach (var (name, digest) in cases)
        {
            var observed = await actor.InvokeAsync(async context =>
            {
                if (name == Calls)
                {
                    // Measure calls independently of any collector work.
                    await runtime.Modules.Call(
                        context,
                        Guard.ErlangModule,
                        Guard.ProcessFlag,
                        A(Budget.Minimum),
                        I(Headroom)
                    );
                    Equal(A(Collector.True), await runtime.Modules.Call(context, Guard.ErlangModule, Collector.Function));
                    var info = (TupleTerm)await runtime.Modules.Call(
                        context,
                        Guard.ErlangModule,
                        Guard.ProcessInfo,
                        context.Self,
                        A(Arena.HeapSize)
                    );
                    if (((Integer)info.Items[1]).Value < Headroom)
                        throw new InvalidOperationException(Failure);
                }

                return await runtime.Modules.Call(
                    context,
                    subject,
                    Run,
                    A(name)
                );
            });
            string actual = Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(observed)));
            if (actual != digest)
                throw new InvalidOperationException($"{Failure} {name} {actual} {observed}");
        }
    }
}
