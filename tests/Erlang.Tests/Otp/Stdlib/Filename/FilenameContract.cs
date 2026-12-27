using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using static Erlang.Tests.FilenameContractNames;

namespace Erlang.Tests;

internal static class FilenameContract
{
    internal static IEnumerable<RuntimeModuleSelection> Selection(byte[]? original)
    {
        yield return RuntimeModuleSelection.Managed(Runtime);
        yield return RuntimeModuleSelection.Managed(FileApi, [Runtime, GenServer]);
        yield return RuntimeModuleSelection.Managed(GenServer, [Runtime, Gen]);
        yield return RuntimeModuleSelection.Managed(Gen, [Runtime]);
        yield return RuntimeModuleSelection.Managed(Application, [Runtime]);
        yield return RuntimeModuleSelection.Managed(Persistent);
        yield return RuntimeModuleSelection.Managed(OS, OsDependencies);
        yield return RuntimeModuleSelection.Managed(Init, [Runtime]);
        yield return RuntimeModuleSelection.Managed(Binary);
        yield return RuntimeModuleSelection.Managed(ListsApi);
        yield return RuntimeModuleSelection.Managed(UnicodeUtil);
        yield return RuntimeModuleSelection.Managed(Unicode, [ListsApi, UnicodeUtil]);
        yield return RuntimeModuleSelection.Managed(Text, [ListsApi, UnicodeUtil, Unicode]);
        yield return original is null ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, original, Dependencies);
    }

    internal static void Require(bool valid)
    {
        if (!valid)
            throw new InvalidDataException(Failure);
    }

    internal static void Receipt(ProcessRuntime vm, bool managed)
    {
        var selected = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(selected.RegistryImports.Count == 0);
        Require(managed
            ? selected.Backend == RuntimeModuleBackend.Managed && selected.ManagedAssemblies.Count > 0 && selected.InputSha256 is null
            : selected.Backend == RuntimeModuleBackend.Beam && selected.InputSha256 == BeamDigest);
        if (managed)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(entry =>
                entry.Backend == RuntimeModuleBackend.Managed && entry.InputSha256 is null && entry.RegistryImports.Count == 0));
        }
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? original)
    {
        bool managed = original is null;
        bool windows = OperatingSystem.IsWindows();
        var options = new RuntimeLibraryStartupOptions { StartWorkingDirectoryServer = true, ManagedOnly = managed };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(Selection(original)), options, CancellationToken.None);
        Receipt(vm, managed);
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var requested = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(signature => (((Atom)signature.Items[0]).Name, (int)((Integer)signature.Items[1]).Value))
            .ToHashSet();
        var exported = vm.LibrarySelection.Modules.Single(entry => entry.Module == Module).Exports
            .Where(entry => entry.Name != Metadata).Select(entry => (entry.Name, entry.Arity));
        Require(requested.Count == SignatureCount && requested.SetEquals(exported));

        int success = 0;
        int errors = 0;
        var scenarios = new List<Term>();
        Exception? failure = null;
        var caller = vm.Spawn(async context =>
        {
            try
            {
                await CurrentDirectory(context);
                foreach (TupleTerm scenario in Cons.Items(data.Items[1]))
                {
                    if (!windows && scenario.Items[0] is not Atom { Name: Portable })
                        continue;

                    foreach (TupleTerm setting in Cons.Items(scenario.Items[1]))
                    {
                        if (setting.Items[1] is Atom { Name: False })
                            await vm.Modules.Call(
                                context,
                                OS,
                                Unset,
                                setting.Items[0]
                            );
                        else
                            await vm.Modules.Call(
                                context,
                                OS,
                                Put,
                                setting.Items[0],
                                setting.Items[1]
                            );
                    }

                    var values = new List<Term>();
                    foreach (TupleTerm row in Cons.Items(scenario.Items[2]))
                    {
                        var function = ((Atom)row.Items[0]).Name;
                        var arguments = Cons.Items(row.Items[1]).ToArray();
                        Term observed;
                        try
                        {
                            var value = await vm.Modules.Call(
                                context,
                                Module,
                                function,
                                arguments
                            );
                            observed = Term.Tuple(Term.A(Ok), value);
                            requested.Remove((function, arguments.Length));
                            success++;
                        }
                        catch (ErlangException error)
                        {
                            observed = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                            errors++;
                        }
                        if (!observed.Equals(row.Items[2]))
                            throw new InvalidDataException($"{Failure} {scenario.Items[0]} {success + errors} {row} {observed}");

                        values.Add(Term.Tuple(row.Items[0], row.Items[1], observed));
                    }
                    scenarios.Add(Term.Tuple(scenario.Items[0], scenario.Items[1], Cons.From(values)));
                }
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var reason = await caller.Completion.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds));
        if (failure != null)
            ExceptionDispatchInfo.Capture(failure).Throw();
        Require(reason is Atom { Name: Normal });
        Receipt(vm, managed);
        var output = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(scenarios)));
        if (windows)
        {
            Require(output.AsSpan().SequenceEqual(fixture));
            if (Convert.ToHexString(SHA256.HashData(fixture)) == InputsDigest)
                Require(requested.Count == 0 && success == Successes && errors == Exceptions);
        }
        else
            Require(success == PortableCount && errors == 0);

        return output;
    }

    private static async ValueTask CurrentDirectory(ProcessContext context)
    {
        var answer = await context.Runtime.Modules.Call(context, FileApi, Cwd);
        Require(answer is TupleTerm { Items: [Atom { Name: Ok }, _] });
        var directory = ((TupleTerm)answer).Items[1];
        var expected = await context.Runtime.Modules.Call(
            context,
            Module,
            Absname,
            Term.String(Component),
            directory
        );
        var actual = await context.Runtime.Modules.Call(
            context,
            Module,
            Absname,
            Term.String(Component)
        );
        Require(expected.Equals(actual));
    }
}
