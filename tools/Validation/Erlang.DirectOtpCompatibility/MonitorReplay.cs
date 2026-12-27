using Erlang;
using System.Text;
using System.Text.Json;
using static DirectCheckNames;
using static Erlang.Term;
using static MonitorCheckNames;

internal static class MonitorReplay
{
    private static async ValueTask<int> Check(ProcessContext context, TupleTerm[] rows)
    {
        async ValueTask<Term> Change(bool enable)
            => await context.Runtime.Modules.Call(
                context,
                ErlangModule,
                ErlangModuleNames.ProcessFlag,
                [A(ChangeFlag), A(enable ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False)]
            );

        int count = 0;
        foreach (TupleTerm row in rows)
        {
            if (row.Items is not [var flags, var expected, Integer previous, Integer added])
                throw new InvalidDataException(Invalid);
            var values = new List<Term>();
            foreach (Term flag in Cons.Items(flags))
            {
                values.Add(await context.Runtime.Modules.Call(
                    context,
                    Network,
                    ChangeFlag,
                    [flag]
                ));
                count++;
            }
            if (!expected.Equals(Cons.From(values)) || !previous.Equals(await Change(true))
                || !added.Equals(await Change(false)) || !I(0).Equals(await Change(false)))
                throw new InvalidDataException(Mismatch + row);
        }

        return count;
    }

    internal static async Task<int> Run(string[] args)
    {
        bool original = args[2] == Original;
        var selected = original
            ? RuntimeModuleSelection.BeamWithRegistryImports(Network, File.ReadAllBytes(Path.Combine(args[3], Image)), [ErlangModule])
            : RuntimeModuleSelection.Managed(Network, [ErlangModule]);
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([selected, RuntimeModuleSelection.Managed(ErlangModule)]),
            new RuntimeLibraryStartupOptions { ManagedOnly = !original },
            CancellationToken.None
        );
        var owner = runtime.LibrarySelection.Modules.Single(module => module.Module == Network);
        if (original ? owner.Backend != RuntimeModuleBackend.Beam || owner.InputSha256 != Digest
            : owner.Backend != RuntimeModuleBackend.Managed || owner.ManagedAssemblies.Count == 0)
            throw new InvalidDataException(WrongOwner + Network);
        if (!runtime.Modules.HasExport(Network, ChangeFlag, 1)
            || (runtime.Modules.SourceOwner(Network, ChangeFlag, 1) is PreparedBeamImage) != original)
            throw new InvalidDataException(WrongOwner + Network);

        var capture = ExternalTermFormat.Decode(File.ReadAllBytes(args[1]));
        if (capture is not TupleTerm { Items: [BitString digest, var data] }
            || Encoding.ASCII.GetString(digest.ToArray()) != Digest)
            throw new InvalidDataException(Invalid);
        var rows = Cons.Items(data).Cast<TupleTerm>().ToArray();
        if (rows.Length != Sequences)
            throw new InvalidDataException(Invalid);
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                done.TrySetResult(await Check(context, rows));
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        await worker.Completion.WaitAsync(LinkedCheckNames.Deadline);
        int passed = await done.Task.WaitAsync(LinkedCheckNames.Deadline);
        if (!original)
            runtime.AssertManagedOnly();
        var report = new
        {
            mode = args[2],
            runtime.ManagedOnly,
            backend = owner.Backend.ToString(),
            owner.InputSha256,
            owner.ManagedAssemblies,
            module = Network,
            function = ChangeFlag,
            arity = 1,
            sequences = rows.Length,
            total = Calls,
            passed
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        return passed == Calls ? 0 : 1;
    }
}
