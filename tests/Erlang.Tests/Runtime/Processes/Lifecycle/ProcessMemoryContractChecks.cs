using System.Globalization;
using System.Text;
using static Erlang.Term;
using static Erlang.Tests.ProcessMemoryContractNames;

namespace Erlang.Tests;

internal static partial class ProcessMemoryContractChecks
{
    private static byte[] Read(string name)
    {
        using var input = typeof(ProcessMemoryContractChecks).Assembly.GetManifestResourceStream(Resource + name)!;
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }

    private static void Load(ProcessRuntime vm, string name, params string[] dependencies)
    {
        using var image = vm.Modules.PrepareBeam(Read(name + Image), new BeamDependencySelection(dependencies));
        Require(vm.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
    }

    internal static Task Identities() => Compare(Identity, 2);

    internal static Task Entries() => Compare(Dictionary, 8);

    internal static Task MagicReferences() => Compare(Magic, 8);

    private static async Task LoadResources(ProcessRuntime vm)
    {
        using var facet = CountersOriginalPreparation.Prepare(vm, vm.Modules);
        await vm.InitializeModulesAsync(registry =>
        {
            Require(registry.PublishPreparedBeam(facet).Status == BeamPublicationStatus.Published);
            RuntimeBootstrapAtomics.Register(vm, registry);
        });
        var dependencies = new BeamDependencySelection([
            ProcessMemoryContractNames.Runtime, AtomicsHostNames.Internal, AtomicsHostNames.Atomics,
            Counters, ProcessMemoryContractNames.Binary, AtomicsHostNames.Maps, AtomicsHostNames.Lists
        ]);
        using var atomics = vm.Modules.PrepareBeam(AtomicsHostAccess.Resource(AtomicsHostNames.Atomics + Image), dependencies);
        using var counters = vm.Modules.PrepareBeam(Read(Counters + Image), dependencies);
        using var worker = vm.Modules.PrepareBeam(Read(Magic + Image), dependencies);
        Require(vm.Modules.PublishPreparedBeam([atomics, counters, worker]).Status == BeamPublicationStatus.Published);
    }

    private static async Task Compare(string name, int count)
    {
        await using var vm = new ProcessRuntime(2);
        if (name == Identity)
        {
            await DebugSameHostAccess.Initialize(vm);
            Load(
                vm,
                name,
                ProcessMemoryContractNames.Runtime,
                Debug
            );
        }
        if (name == Magic)
            await LoadResources(vm);
        var direct = name == Dictionary ? BeamModule.Prepare(Read(name + Image)) : null;
        Term rows = vm.ImportExternalTerm(Read(name + Values)).Term;
        var seen = new HashSet<Term>();
        foreach (TupleTerm pair in Cons.Items(rows))
        {
            var key = pair.Items[0];
            if (name == Magic)
                Require(key is Atom
                {
                    Name: Invalid or SinglePattern or Multi or Large or AtomicsHostNames.Atomics
                    or Counter or ConcurrentCounter or Remote
                });

            Require(seen.Add(key));
            await using var actor = new RuntimeNodeFoundationHostActor(vm);
            var actual = await actor.InvokeAsync(async context => direct is null
                ? await vm.Modules.Call(
                    context,
                    name,
                    Run,
                    key
                )
                : await direct.Invoke(context, Run, key));
            Term expected = pair.Items[1];
            if (name == Magic && key is Atom { Name: ConcurrentCounter })
            {
                // magic_case runs with two schedulers and seven cells. OTP's debug CountersRef
                // contains a further UWord ulen before the three cache lines. Check the original
                // five release snapshots before deriving the build-specific absolute byte count.
                Require(expected.Equals(ConcurrentSnapshots(224)));
                const int bytes = CountersPrefixNames.CellsOffset - CountersPrefixNames.DestructorOffset
                    + 3 * CountersPrefixNames.CacheLineBytes;
                expected = ConcurrentSnapshots(bytes);
            }
            Require(actual.Equals(expected));
        }
        Require(seen.Count == count);
    }

    private static Term ConcurrentSnapshots(int bytes)
    {
        var empty = Tuple(Nil.Value, Nil.Value);
        var live = Tuple(List(Tuple(I(bytes), I(1))), Nil.Value);

        return Tuple(
            empty,
            live,
            live,
            live,
            empty
        );
    }

    internal static Task Copy() => Snapshots(Get);

    internal static Task Remove() => Snapshots(Erase);

    // Captured on OTP 29.2.1. The order is part of the protocol, including
    // the first idle receive before any explicit full sweep.
    private static async Task Snapshots(string operation)
    {
        var rows = Encoding.ASCII.GetString(Read(Snapshot + Table))
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ')).ToArray();
        Require(rows.Length == Sizes.Length * Stages * 2 && rows.All(row => row.Length == Fields));
        var expected = rows.Where(row => row[1] == operation).ToDictionary(row => (Number(row[0]), Number(row[2])),
            row => row.Skip(3).Select(Number).ToArray());
        Require(expected.Count == Sizes.Length * Stages);
        await using var vm = new ProcessRuntime(4);
        Load(vm, Snapshot, ProcessMemoryContractNames.Runtime);
        await using var host = new RuntimeNodeFoundationHostActor(vm);
        foreach (int size in Sizes)
        {
            await host.InvokeAsync(async context =>
            {
                var pid = (Pid)await vm.Modules.Call(
                    context,
                    Snapshot,
                    Start,
                    context.Self
                );
                try
                {
                    await Expect(context, Ready);
                    await CompareState(context, pid, expected[(size, -1)]);
                    int stage = 0;
                    foreach (Term command in new Term[] { I(size), A(operation), A(Minor), A(Minor), A(Major) })
                    {
                        vm.Send(pid, command);
                        await Expect(context, Done);
                        await CompareState(context, pid, expected[(size, stage++)]);
                    }
                    vm.Send(pid, A(Inspect));
                    var entries = await context.ReceiveAsync<Term>(v => v, Deadline) ?? throw new TimeoutException(Failure);
                    var ids = new HashSet<int>();
                    foreach (TupleTerm pair in Cons.Items(entries))
                    {
                        int key = Int(pair.Items[0]);
                        Require(key > 0 && key <= size && ids.Add(key) && pair.Items.Count == 2
                            && pair.Items[1].Equals(pair.Items[0]));
                    }
                    Require(ids.Count == size);
                    await Expect(context, Done);
                }
                finally
                {
                    vm.Send(pid, A(Stop));
                }

                return Nil.Value;
            });
        }
    }

    private static async Task CompareState(ProcessContext context, Pid pid, int[] expected)
    {
        var keys = List(
            A(Memory),
            A(Total),
            A(Details),
            A(Policy)
        );
        Term state = await context.Runtime.Modules.Call(
            context,
            ProcessMemoryContractNames.Runtime,
            Info,
            pid,
            keys
        );
        var pairs = Cons.Items(state).Cast<TupleTerm>().ToArray();
        Require(pairs.Select(pair => pair.Items[0]).SequenceEqual(Cons.Items(keys)));
        int total = Int(pairs[1].Items[1]);
        int extra = Int(pairs[0].Items[1]) - Width * total;
        var fields = pairs.Skip(2).SelectMany(pair => Cons.Items(pair.Items[1])).Cast<TupleTerm>()
            .ToDictionary(pair => ((Atom)pair.Items[0]).Name, pair => pair.Items[1], StringComparer.Ordinal);
        int[] actual = [total, extra, .. Statistics.Select(key => Int(fields[key]))];
        Require(actual.SequenceEqual(expected));
    }

    private static async Task Expect(ProcessContext context, string name)
        => Require(A(name).Equals(await context.ReceiveAsync<Term>(value => value, Deadline)));

    private static int Number(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    private static int Int(Term value) => checked((int)((Integer)value).Value);
}
