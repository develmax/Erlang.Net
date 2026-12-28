using System.Security.Cryptography;
using static Erlang.Tests.DelayedFileNames;

namespace Erlang.Tests;

internal sealed partial class DelayedFileContract : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory(Root);
    private string PathName => Path.Combine(root.FullName, DelayedFileNames.File);
    private Term Filename => Term.String(PathName);
    private Term descriptor = Nil.Value;

    public void Dispose()
    {
        System.IO.File.Delete(PathName);
        root.Delete();
    }

    internal static void Require(bool valid, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!valid) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        foreach (var choice in LocalFileContract.Selection(image)) yield return choice;
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(Proc, [Runtime, Lists, Maps]);
        yield return RuntimeModuleSelection.Managed(Sys, [Runtime, Gen, Lists]);
        yield return RuntimeModuleSelection.Managed(Machine, [Runtime, Gen, Proc, Sys, Maps, Lists]);
        yield return image == null ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, image(Module), [.. Dependencies, Maps]);
    }

    private static async Task Run(Func<string, byte[]>? image, Func<ProcessRuntime, Task> body)
    {
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartDirectoryServer = true,
            StartLocalFileServer = true,
            AllowLocalFileWrites = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        var entry = vm.LibrarySelection.Modules.Single(choice => choice.Module == Module);
        Require(entry.RegistryImports.Count == 0);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
                && item.InputSha256 == null && item.RegistryImports.Count == 0));
        }
        else Require(entry.Backend == RuntimeModuleBackend.Beam && entry.InputSha256 == ImageHash);
        await body(vm);
        if (image == null) vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var rows = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        await Run(
            image,
            async vm =>
        {
            var exports = Cons.Items(input.Items[0]).Cast<TupleTerm>()
                .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
            var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
            Require(exports.Count == Signatures && exports.SetEquals(choice.Exports.Where(item => item.Name != ModuleInfo)
                .Select(item => (item.Name, item.Arity))));
            foreach (TupleTerm group in Cons.Items(input.Items[1]))
            {
                using var tree = new DelayedFileContract();
                var output = new List<Term>();
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    foreach (TupleTerm row in Cons.Items(group.Items[1]))
                    {
                        var op = row.Items[0];
                        var actual = await tree.Observe(caller, op);
                        ++count;
                        if (!actual.Equals(row.Items[1]))
                            failures.Add($"{count} {group.Items[0]} {op} expected {row.Items[1]}, got {actual}");
                        output.Add(Term.Tuple(op, actual));
                    }
                }
                );
                rows.Add(Term.Tuple(group.Items[0], Cons.From(output)));
            }
        }
        );
        if (failures.Count != 0)
            throw new InvalidDataException($"{Failure} {failures.Count}/{count}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        byte[] result = ExternalTermFormat.Encode(Term.Tuple(input.Items[0], Cons.From(rows)));
        Require(rows.Count == Groups && count == Operations && fixture.AsSpan().SequenceEqual(result));

        return result;
    }

    private static Term Boolean(bool value) => Term.A(value ? True : False);

    private static async ValueTask<Term> Describe(ProcessContext caller, Term device)
    {
        if (device is Pid) return Term.A(Process);
        if (device is TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: List }, var inner] })
            return Term.Tuple(Term.A(ListKind), await Describe(caller, inner));
        if (device is not TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: Module }, MapTerm data] })
            throw new InvalidDataException(Failure);
        var pid = data.Get(Term.A(PidKey));
        var alive = await caller.Runtime.Modules.Call(
            caller,
            Runtime,
            Alive,
            pid
        );

        return Term.Tuple(
            Term.A(RawKind),
            Boolean(caller.Self.Equals(data.Get(Term.A(Owner)))),
            Boolean(data.Get(Term.A(BufferKey)) is ReferenceTerm),
            data.Get(Term.A(Delay)),
            alive,
            Cons.From(data.Entries.Select(item => item.Key).Order())
        );
    }
}
