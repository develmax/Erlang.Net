using System.Security.Cryptography;
using System.Text;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory(Root);
    private Term descriptor = Nil.Value;
    private Term buffer = Nil.Value;

    private LocalFileContract() => root.CreateSubdirectory(Folder);

    public void Dispose()
    {
        foreach (var path in root.EnumerateFiles())
            if (path.Attributes.HasFlag(FileAttributes.ReadOnly))
                path.Attributes &= ~FileAttributes.ReadOnly;
        root.Delete(true);
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        foreach (var selection in OsContract.Selection(null))
            if (selection.Module is not FileApi and not PrimFile)
                yield return selection;
        yield return RuntimeModuleSelection.Managed(Proplists);
        yield return RuntimeModuleSelection.Managed(Network);
        yield return RuntimeModuleSelection.Managed(PrimBuffer, [Runtime]);
        yield return RuntimeModuleSelection.Managed(PrimFile, [Runtime, PrimBuffer, FileApi]);
        yield return RuntimeModuleSelection.Managed(Server, [Runtime, Raw, Unicode]);
        if (image == null)
        {
            yield return RuntimeModuleSelection.ManagedFileIoRequests();
            yield return RuntimeModuleSelection.Managed(Raw, [Runtime, PrimFile, ListLayer]);
            yield return RuntimeModuleSelection.Managed(ListLayer, [Runtime, Raw]);
            yield return RuntimeModuleSelection.Managed(FileApi, [Runtime, Filename, GenServer, Io, ListsApi, PrimFile, Raw, Proplists]);
        }
        else
        {
            yield return RuntimeModuleSelection.BeamWithRegistryImports(Io, image(Io), [Runtime, Unicode, Network]);
            yield return RuntimeModuleSelection.Beam(Raw, image(Raw), [Runtime, ListsApi, PrimFile]);
            yield return RuntimeModuleSelection.Beam(ListLayer, image(ListLayer), [Runtime, ListsApi, Raw]);
            yield return RuntimeModuleSelection.BeamWithRegistryImports(FileApi, image(FileApi),
                [Runtime, Filename, GenServer, Io, ListsApi, PrimFile, Raw, Proplists]);
        }
    }

    internal static void Require(
        bool condition,
        [System.Runtime.CompilerServices.CallerMemberName] string function = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        if (!condition) throw new InvalidDataException($"{Failure} {function} at line {line}");
    }

    private static Task Run(Func<string, byte[]>? image, bool writes, Func<ProcessContext, Task> body)
        => RunRuntime(image, writes, vm => OsContract.Exercise(vm, body));

    private static async Task RunRuntime(
        Func<string, byte[]>? image,
        bool writes,
        Func<ProcessRuntime, Task> body,
        bool changeDirectory = false
    )
    {
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartDirectoryServer = true,
            AllowDirectoryCreation = writes,
            StartLocalFileServer = true,
            AllowLocalFileWrites = writes,
            AllowWorkingDirectoryChanges = changeDirectory
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(module => module.Backend == RuntimeModuleBackend.Managed
                && module.RegistryImports.Count == 0 && module.InputSha256 is null));
        }
        else
        {
            foreach (var (name, digest) in Images)
            {
                var entry = vm.LibrarySelection.Modules.Single(module => module.Module == name);
                Require(entry.Backend == RuntimeModuleBackend.Beam && entry.InputSha256 == digest);
                string[] deferred = name switch
                {
                    FileApi => FileImports,
                    Io => IoImports,
                    _ => []
                };
                Require(entry.RegistryImports.SequenceEqual(deferred, StringComparer.Ordinal));
            }
            Require(vm.LibrarySelection.Modules.Where(module => !Images.ContainsKey(module.Module))
                .All(module => module.Backend == RuntimeModuleBackend.Managed && module.RegistryImports.Count == 0
                    && module.InputSha256 is null));
        }
        await body(vm);
        if (image == null) vm.AssertManagedOnly();
    }

    private static Term Flag(bool value) => Term.A(value ? True : False);

    private Term Arg(Term value)
    {
        if (value is Atom { Name: DescriptorKey }) return descriptor;
        if (value is Atom { Name: BufferKey }) return buffer;
        if (value is not TupleTerm { Items: [Atom { Name: PathKey or BinaryKey or NestedKey } key, var relative] })
            return value;
        string path = Path.GetFullPath(Path.Combine(root.FullName, Term.Text(relative)));
        Require(path.StartsWith(root.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        return key.Name switch
        {
            BinaryKey => new BitString(Encoding.UTF8.GetBytes(path)),
            NestedKey => Term.List(Nil.Value, Term.List(Term.String(path)), Nil.Value),
            _ => Term.String(path)
        };
    }

    private static Term Shape(Term device, Pid owner)
    {
        if (device is Pid) return Term.A(Process);
        if (device is TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: ListLayer }, var child] })
            return Term.Tuple(Term.A(ListType), Shape(child, owner));
        if (device is not TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: PrimFile }, MapTerm map] })
            throw new InvalidDataException(Failure);
        var fields = map.Entries.Select(item => (Atom)item.Key).OrderBy(item => item.Name, StringComparer.Ordinal);

        return Term.Tuple(
            Term.A(PrimFile),
            Flag(map.Get(Term.A(Handle)) is ReferenceTerm),
            Flag(map.Get(Term.A(Owner)).Equals(owner)),
            Cons.From(fields),
            map.TryGet(Term.A(SizeField), out var size) ? size! : Term.A(Undefined),
            Flag(map.TryGet(Term.A(BufferField), out var cache) && cache is ReferenceTerm)
        );
    }

    private async ValueTask<Term> Observe(ProcessContext context, TupleTerm call)
    {
        var module = ((Atom)call.Items[0]).Name;
        var name = ((Atom)call.Items[1]).Name;
        var arguments = Cons.Items(call.Items[2]).Select(value => value is Atom { Name: SelfKey } ? context.Self : Arg(value)).ToArray();
        if (module == RequestTag)
        {
            Require(name == FileRequest && descriptor is Pid && arguments.Length == 1);
            var tag = context.Runtime.MakeReference();
            context.Runtime.Send((Pid)descriptor, Term.Tuple(
                Term.A(RequestTag),
                context.Self,
                tag,
                arguments.Single()
            ));

            return (await context.ReceiveAsync(value =>
                value is TupleTerm { Items: [Atom { Name: ReplyTag }, var key, var reply] } && key.Equals(tag)
                    ? reply : null))!;
        }
        try
        {
            var result = await context.Runtime.Modules.Call(
                context,
                module,
                name,
                arguments
            );
            if (name == Open && result is TupleTerm { Items: [Atom { Name: Ok }, var device] })
            {
                descriptor = device;

                return Term.Tuple(Term.A(Ok), Shape(device, context.Self));
            }
            if (module == PrimBuffer && name == New)
            {
                buffer = result;

                return Flag(result is ReferenceTerm);
            }
            if (result is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items.Count: InfoArity } info] }
                && info.Items[0] is Atom { Name: LocalFileContractNames.FileInfo })
                return Term.Tuple(Term.A(Ok), Term.Tuple(
                    info.Items[1],
                    info.Items[2],
                    info.Items[3],
                    info.Items[ModeIndex]
                ));

            return result;
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
        }
    }

    internal static async Task RoundTrip(byte[] fixture, Func<string, byte[]>? image)
    {
        using var tree = new LocalFileContract();
        await Run(
            image,
            true,
            async context =>
        {
            ValueTask<Term> Call(string name, params Term[] args) => context.Runtime.Modules.Call(
                context,
                FileApi,
                name,
                args
            );
            var path = Term.String(Path.Combine(tree.root.FullName, Owner));
            Require(context.Runtime.Modules.HasExport(PrimFile, WriteFile, 2));
            Require(!context.Runtime.Modules.HasExport(PrimFile, WriteFile, 3));
            Require(context.Runtime.Modules.HasExport(FileApi, WriteFile, 3));
            var bytes = new BitString("ab\r\nc"u8.ToArray());
            Require(await context.Runtime.Modules.Call(
                context,
                PrimFile,
                WriteFile,
                path,
                bytes
            ) is Atom { Name: Ok });
            Require((await Call(ReadFile, path)).Equals(Term.Tuple(Term.A(Ok), bytes)));
            Require(await Call(Delete, path) is Atom { Name: Ok });
            foreach (var mode in new[] { Term.List(Term.A(Binary)), Term.List(Term.A(Binary), Term.A(RawKind)) })
            {
                Require(await Call(
                    WriteFile,
                    path,
                    bytes,
                    mode
                ) is Atom { Name: Ok });
                var opened = await Call(Open, path, mode);
                if (opened is not TupleTerm { Items: [Atom { Name: Ok }, var fd] }) throw new InvalidDataException(Failure);
                Require((await Call(Read, fd, Term.I(5))).Equals(Term.Tuple(Term.A(Ok), bytes)));
                Require(await Call(Close, fd) is Atom { Name: Ok });
                Require(await Call(Delete, path) is Atom { Name: Ok });
            }
            var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
            var units = Cons.Items(data.Items[1]).Cast<TupleTerm>().Single(group => group.Items[0] is Atom { Name: Units });
            foreach (TupleTerm row in Cons.Items(units.Items[1]))
                Require((await tree.Observe(context, (TupleTerm)row.Items[0])).Equals(row.Items[1]));
        }
        );
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image, bool singleActor = false)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == FixtureHash);
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var groups = new List<Term>();
        var failures = new List<string>();
        int total = 0, caught = 0;
        using var tree = new LocalFileContract();
        await RunRuntime(
            image,
            true,
            async vm =>
        {
            var exports = vm.LibrarySelection.Modules.Single(module => module.Module == FileApi).Exports;
            Require(signatures.Count == ExportCount && signatures.SetEquals(exports.Where(entry => entry.Name != Metadata)
                .Select(entry => (entry.Name, entry.Arity))));

            async Task Group(ProcessContext context, TupleTerm group)
            {
                tree.descriptor = tree.buffer = Nil.Value;
                var rows = new List<Term>();
                foreach (TupleTerm row in Cons.Items(group.Items[1]))
                {
                    ++total;
                    var call = (TupleTerm)row.Items[0];
                    var actual = await tree.Observe(context, call);
                    if (actual is TupleTerm { Items: [Atom { Name: ExceptionTag }, _, _] }) caught++;
                    if (!actual.Equals(row.Items[1]))
                        failures.Add($"{total} {group.Items[0]} {call.Items[0]}:{call.Items[1]} expected {row.Items[1]}, got {actual}");
                    rows.Add(Term.Tuple(call, actual));
                }
                groups.Add(Term.Tuple(group.Items[0], Cons.From(rows)));
            }
            if (singleActor)
            {
                await OsContract.Exercise(vm, async context =>
                {
                    foreach (TupleTerm group in Cons.Items(data.Items[1]))
                        await Group(context, group);
                });
            }
            else
            {
                foreach (TupleTerm group in Cons.Items(data.Items[1]))
                    await OsContract.Exercise(vm, context => Group(context, group));
            }
        }
        );
        if (failures.Count > 0)
            throw new InvalidDataException($"{Failure} {failures.Count} of {total}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Require(total == CaseCount && caught == Exceptions && groups.Count == GroupCount);
        Require(!tree.root.EnumerateDirectories().Any(item => item.Name != Folder));
        Require(!Directory.EnumerateFileSystemEntries(Path.Combine(tree.root.FullName, Folder)).Any());
        var files = tree.root.EnumerateFiles().OrderBy(item => item.Name, StringComparer.Ordinal);
        var snapshot = Cons.From(files.Select(item => Term.Tuple(Term.String(item.Name),
            Term.Tuple(Term.A(Ok), new BitString(File.ReadAllBytes(item.FullName))))));
        byte[] output = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(groups), snapshot));
        Require(fixture.AsSpan().SequenceEqual(output));

        return output;
    }
}
