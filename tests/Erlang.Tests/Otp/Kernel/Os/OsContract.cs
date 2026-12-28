using System.Runtime.ExceptionServices;
using static Erlang.Tests.OsContractNames;

namespace Erlang.Tests;

internal static partial class OsContract
{
    internal static IEnumerable<RuntimeModuleSelection> Selection(byte[]? image)
    {
        foreach (var selection in FilenameContract.Selection(null))
            if (selection.Module != Module && selection.Module != FileApi)
                yield return selection;
        yield return RuntimeModuleSelection.Managed(PrimFile, [Runtime]);
        yield return RuntimeModuleSelection.Managed(FileApi, [Runtime, FilenameContractNames.GenServer, PrimFile]);
        yield return image is null
            ? RuntimeModuleSelection.Managed(Module, FilenameContractNames.OsDependencies)
            : RuntimeModuleSelection.Beam(Module, image, FilenameContractNames.OsDependencies);
    }

    internal static void Require(bool valid)
    {
        if (!valid)
            throw new InvalidDataException(Failure);
    }

    internal static async Task Exercise(ProcessRuntime vm, Func<ProcessContext, Task> body)
    {
        Exception? failure = null;
        var caller = vm.Spawn(async context =>
        {
            try
            {
                await body(context);
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var reason = await caller.Completion.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds));
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
        Require(reason is Atom { Name: Normal });
    }

    internal static async Task Run(byte[]? image, Func<ProcessContext, Task> body)
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image is null, StartFileMetadataServer = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        var entry = vm.LibrarySelection.Modules.Single(module => module.Module == Module);
        Require(entry.RegistryImports.Count == 0);
        if (image is null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(module => module.Backend == RuntimeModuleBackend.Managed
                && module.RegistryImports.Count == 0 && module.InputSha256 is null));
            Require(entry.ManagedAssemblies.Count > 0);
        }
        else
            Require(entry.Backend == RuntimeModuleBackend.Beam && entry.InputSha256 == ImageHash);

        await Exercise(vm, body);
        if (image is null)
            vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image)
    {
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var scenarios = new List<Term>();
        int success = 0;
        int errors = 0;
        await Run(
            image,
            async context =>
        {
            var vm = context.Runtime;
            var exports = vm.LibrarySelection.Modules.Single(module => module.Module == Module).Exports;
            Require(signatures.Count == SignatureCount && signatures.SetEquals(exports.Where(entry => entry.Name != Metadata)
                .Select(entry => (entry.Name, entry.Arity))));
            foreach (TupleTerm scenario in Cons.Items(data.Items[1]))
            {
                if (!OperatingSystem.IsWindows() && scenario.Items[0] is not Atom { Name: Portable })
                    continue;

                var rows = new List<Term>();
                foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                {
                    var function = ((Atom)row.Items[0]).Name;
                    var args = Cons.Items(row.Items[1]).ToArray();
                    Term observed;
                    try
                    {
                        var result = await vm.Modules.Call(
                            context,
                            Module,
                            function,
                            args
                        );
                        observed = Term.Tuple(Term.A(Ok), result);
                        success++;
                    }
                    catch (ErlangException error)
                    {
                        observed = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                        errors++;
                    }
                    if (!observed.Equals(row.Items[2]))
                        throw new InvalidDataException($"{Failure} {scenario.Items[0]} {success + errors} {function}/{args.Length}");
                    rows.Add(Term.Tuple(row.Items[0], row.Items[1], observed));
                }
                scenarios.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
            }
            await Live(context);
        }
        );
        var output = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(scenarios)));
        if (OperatingSystem.IsWindows())
        {
            Require(success == Results && errors == Exceptions);
            Require(output.AsSpan().SequenceEqual(fixture));
        }
        else
            Require(success + errors == PortableCount);

        return output;
    }
}
