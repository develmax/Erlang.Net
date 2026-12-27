using Erlang;
using System.Text.Json;
using static LinkedCheckNames;

internal static class LinkedAdmission
{
    private static RuntimeLibrarySelection Select(
        string caller,
        string dependency,
        byte[] bytes,
        bool all
    )
    {
        string[] imports = dependency == Supervisor ? [Supervisor] : [Supervisor, dependency];
        List<RuntimeModuleSelection> choices =
        [
            RuntimeModuleSelection.Managed(caller, imports),
            RuntimeModuleSelection.Beam(dependency, bytes)
        ];
        foreach (string name in ServiceModules)
            if (name != dependency && (all || name == Supervisor))
                choices.Add(RuntimeModuleSelection.Managed(name));

        return new RuntimeLibrarySelection(choices);
    }

    private static async Task<string> MissingTarget(TupleTerm row)
    {
        if (row.Items is not [Atom module, Atom dependency, Atom function, Integer arity, BitString image])
            throw new InvalidDataException(DirectCheckNames.Invalid);
        string detail = module.Name + Missing + dependency.Name + FunctionSeparator + function.Name + AritySeparator + arity.Value;
        try
        {
            await using var unused = await ProcessRuntime.CreateAsync(Select(
                module.Name,
                dependency.Name,
                image.ToArray(),
                false
            ));
        }
        catch (InvalidOperationException error) when (error.Message.Contains(detail, StringComparison.Ordinal))
        {
            return detail;
        }

        throw new InvalidDataException(DirectCheckNames.MissingImport + detail);
    }

    internal static async Task<int> Check(string file)
    {
        var capture = (TupleTerm)ExternalTermFormat.Decode(await File.ReadAllBytesAsync(file));
        var refused = new List<string>();
        foreach (var row in Cons.Items(capture.Items[0]).Cast<TupleTerm>())
            refused.Add(await MissingTarget(row));
        if (refused.Distinct(StringComparer.Ordinal).Count() != MissingExports ||
            capture.Items[1] is not TupleTerm { Items: [Atom module, Atom callback, BitString image, var digest, TupleTerm exercise] })
            throw new InvalidDataException(DirectCheckNames.Invalid);
        var selection = Select(
            module.Name,
            callback.Name,
            image.ToArray(),
            true
        );
        await using var runtime = await ProcessRuntime.CreateAsync(selection);
        var original = runtime.LibrarySelection.Modules.Single(entry => entry.Module == callback.Name);
        var managed = runtime.LibrarySelection.Modules.Single(entry => entry.Module == module.Name);
        if (original.InputSha256 != Term.Text(digest) || original.Backend != RuntimeModuleBackend.Beam
            || managed.Backend != RuntimeModuleBackend.Managed || managed.ManagedAssemblies.Count == 0)
            throw new InvalidDataException(DirectCheckNames.Invalid);
        var test = LinkedCase.Parse(module.Name, exercise);
        var finished = new TaskCompletionSource<DirectObservation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                finished.TrySetResult(await LinkedSupervisor.Observe(context, test));
            }
            catch (Exception error)
            {
                finished.TrySetException(error);
            }

            return Nil.Value;
        });
        var observed = await finished.Task.WaitAsync(Deadline);
        await worker.Completion.WaitAsync(Deadline);
        if (!observed.Match || test.Kind != Lifecycle)
            throw new InvalidDataException(DirectCheckNames.Mismatch + observed.Actual);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            refused,
            managed = managed.Module,
            callback = original.Module,
            original.InputSha256,
            lifecycle = observed.Match
        }));

        return 0;
    }
}
