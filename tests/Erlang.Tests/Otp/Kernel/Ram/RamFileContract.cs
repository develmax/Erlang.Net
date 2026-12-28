using System.Security.Cryptography;
using static Erlang.Tests.RamFileContractNames;

namespace Erlang.Tests;

internal sealed partial class RamFileContract
{
    private readonly Dictionary<string, TupleTerm> handles = new(StringComparer.Ordinal);

    internal static void Require(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(byte[]? image)
    {
        foreach (var choice in OsContract.Selection(null)) yield return choice;
        yield return image is null
            ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, image, Dependencies);
    }

    private static async Task Run(byte[]? image, Func<ProcessRuntime, Task> body)
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(choice.RegistryImports.Count == 0);
        Admission(vm, true);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(choice.ManagedAssemblies.Count > 0);
        }
        else
            Require(choice.Backend == RuntimeModuleBackend.Beam && choice.InputSha256 == ImageHash);
        Require(vm.LibrarySelection.Modules.Where(item => item.Module != Module || image == null)
            .All(item => item.Backend == RuntimeModuleBackend.Managed && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        await body(vm);
        if (image == null) vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var exports = Cons.Items(input.Items[0]).Cast<TupleTerm>()
            .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var scenarios = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        await Run(
            image,
            async vm =>
        {
            var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
            Require(exports.Count == Signatures && exports.SetEquals(choice.Exports.Where(item => item.Name != Metadata)
                .Select(item => (item.Name, item.Arity))));
            foreach (TupleTerm group in Cons.Items(input.Items[1]))
            {
                var state = new RamFileContract();
                var output = new List<Term>();
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    _ = await vm.Modules.Call(
                        caller,
                        Runtime,
                        Flag,
                        Term.A(TrapExit),
                        Term.A(Enabled)
                    );
                    foreach (TupleTerm row in Cons.Items(group.Items[1]))
                    {
                        var actual = await state.Observe(caller, row);
                        ++count;
                        if (!actual.Equals(row.Items[4]))
                            failures.Add($"{count} {group.Items[0]} {row.Items[0]} {row.Items[1]} {row.Items[3]} expected {row.Items[4]}, got {actual}");
                        output.Add(Term.Tuple(
                            row.Items[0],
                            row.Items[1],
                            row.Items[2],
                            row.Items[3],
                            actual
                        ));
                    }
                    foreach (var handle in state.handles.Values)
                    {
                        var closed = await vm.Modules.Call(
                            caller,
                            Runtime,
                            PortInfo,
                            handle.Items[2]
                        );
                        Require(closed is Atom { Name: Missing });
                    }
                }
                );
                scenarios.Add(Term.Tuple(group.Items[0], Cons.From(output)));
            }
        }
        );
        if (failures.Count != 0)
            throw new InvalidDataException($"{Failure} {failures.Count}/{count}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        byte[] result = ExternalTermFormat.Encode(Term.Tuple(input.Items[0], Cons.From(scenarios)));
        Require(count == Operations && scenarios.Count == Groups && fixture.AsSpan().SequenceEqual(result));

        return result;
    }
}
