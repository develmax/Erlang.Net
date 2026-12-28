using System.Security.Cryptography;
using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory(Root);
    private string PathName => Path.Combine(root.FullName, CompressedFileNames.File);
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
        foreach (var choice in DelayedFileContract.Selection(image)) yield return choice;
        yield return RuntimeModuleSelection.Managed(Zlib, [Runtime]);
        foreach (var (name, dependencies) in Dependencies)
        {
            if (image == null) yield return RuntimeModuleSelection.Managed(name, dependencies);
            else if (name == Module) yield return RuntimeModuleSelection.Beam(name, image(name), [Runtime, Machine, Lists]);
            else yield return RuntimeModuleSelection.BeamWithRegistryImports(name, image(name), dependencies);
        }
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
        Require(vm.LibrarySelection.Modules.Single(item => item.Module == Zlib).Backend == RuntimeModuleBackend.Managed);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
                && item.InputSha256 == null && item.RegistryImports.Count == 0));
        }
        else
        {
            foreach (var (name, hash) in Images)
            {
                var entry = vm.LibrarySelection.Modules.Single(item => item.Module == name);
                Require(entry.Backend == RuntimeModuleBackend.Beam && entry.InputSha256 == hash);
                Require(name == Module ? entry.RegistryImports.Count == 0 : entry.RegistryImports.SequenceEqual([Zstd]));
            }
        }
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
            var checkedModules = new HashSet<string>();
            int signatures = 0;
            foreach (TupleTerm entry in Cons.Items(input.Items[0]))
            {
                string name = ((Atom)entry.Items[0]).Name;
                Require(checkedModules.Add(name));
                var exports = Cons.Items(entry.Items[1]).Cast<TupleTerm>()
                    .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
                var choice = vm.LibrarySelection.Modules.Single(item => item.Module == name);
                Require(exports.SetEquals(choice.Exports.Where(item => item.Name != ModuleInfo)
                    .Select(item => (item.Name, item.Arity))));
                signatures += exports.Count;
            }
            Require(signatures == Signatures && checkedModules.SetEquals(Images.Keys));
            foreach (TupleTerm group in Cons.Items(input.Items[1]))
            {
                using var tree = new CompressedFileContract();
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
        if (device is not TupleTerm
            {
                Items: [Atom { Name: Descriptor }, Atom { Name: Module },
            TupleTerm { Items: [var owner, Pid pid] }]
            })
            throw new InvalidDataException(Failure);
        var alive = await caller.Runtime.Modules.Call(
            caller,
            Runtime,
            Alive,
            pid
        );

        return Term.Tuple(Term.A(RawKind), Boolean(caller.Self.Equals(owner)), alive);
    }
}
