using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.DiskServiceNames;
using R = Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskServiceContract(ProcessContext context, Pid server)
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> SelectionFor(Func<string, byte[]>? image)
    {
        yield return RuntimeModuleSelection.Managed(Posix);
        foreach (var item in DiskReaderContract.SelectionFor(image))
            if (image != null || item.Module is not (R.Server or R.Log))
                yield return item;
        if (image != null)
        {
            var bytes = image(Supervisor);
            Require(Convert.ToHexString(SHA256.HashData(bytes)) == ImageDigest);
            yield return RuntimeModuleSelection.Beam(Supervisor, bytes, [R.Supervisor]);
            yield break;
        }
        yield return RuntimeModuleSelection.Managed(R.ProcLib);
        yield return RuntimeModuleSelection.Managed(R.Sys);
        yield return RuntimeModuleSelection.Managed(R.Supervisor);
        yield return RuntimeModuleSelection.Managed(Supervisor, [R.Supervisor]);
        yield return RuntimeModuleSelection.ManagedDiskLog();
        yield return RuntimeModuleSelection.ManagedDiskLogServer();
    }

    private static void Verify(ProcessRuntime vm, TupleTerm fixture, bool original)
    {
        var exports = Cons.Items(fixture.Items[0]).Cast<TupleTerm>()
            .Select(item => (((Atom)item.Items[0]).Name, ((Atom)item.Items[1]).Name, (int)((Integer)item.Items[2]).Value)).ToHashSet();
        var calls = Cons.Items(fixture.Items[1]).Cast<TupleTerm>()
            .Select(item => (((Atom)item.Items[0]).Name, ((Atom)item.Items[1]).Name, (int)((Integer)item.Items[2]).Value)).ToHashSet();
        Require(exports.Count == Exports && calls.Count == Signatures && exports.IsSupersetOf(calls));
        var actual = new HashSet<(string, string, int)>();
        foreach (var item in vm.LibrarySelection.Modules)
        {
            Require(item.RegistryImports.Count == 0);
            if (original && item.Module == Supervisor)
                Require(item.Backend == RuntimeModuleBackend.Beam && item.InputSha256 == ImageDigest);
            else if (original && R.Images.TryGetValue(item.Module, out var digest))
                Require(item.Backend == RuntimeModuleBackend.Beam && digest == item.InputSha256);
            else
                Require(item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 == null);
            if (item.Module is R.Server or R.Log)
            {
                if (!original) Require(item.ManagedAssemblies.Count != 0);
                foreach (var entry in item.Exports.Where(entry => entry.Name != S.ModuleInfo))
                    actual.Add((item.Module, entry.Name, entry.Arity));
            }
        }
        Require(actual.SetEquals(exports));
        if (!original) vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(OperatingSystem.IsWindows() && Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var selection = new RuntimeLibrarySelection(SelectionFor(image));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true,
            AllowWorkingDirectoryChanges = true,
            AllowLocalFileWrites = true
        };
        var host = Environment.CurrentDirectory;
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
            TupleTerm packet;
            using (vm.EnterAtomScope()) packet = (TupleTerm)ExternalTermFormat.Decode(fixture);
            Verify(vm, packet, image != null);
            var results = new List<Term>();
            var errors = new List<string>();
            var groups = Cons.Items(packet.Items[2]).Cast<TupleTerm>().ToArray();
            Require(groups.Length == Groups.Length && Groups.Sum(item => item.Count) == Rows);

            var ready = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);
            var owner = vm.Spawn(caller => Host(caller, ready));
            try
            {
                var registry = await ready.Task.WaitAsync(TimeSpan.FromSeconds(S.Deadline));
                for (int i = 0; i < groups.Length; i++)
                {
                    var group = groups[i];
                    Require(group.Items[0].Equals(A(Groups[i].Name)));
                    Require(Cons.Items(group.Items[1]).Count() == Groups[i].Count);
                    var folder = root.CreateSubdirectory(Groups[i].Name);
                    Require(!folder.Attributes.HasFlag(FileAttributes.ReparsePoint) && folder.Parent!.FullName == root.FullName);
                    var rows = await Run(
                        vm,
                        registry,
                        folder.FullName,
                        group,
                        errors
                    );
                    var files = Snapshot(folder);
                    if (!files.Equals(group.Items[2])) errors.Add($"{group.Items[0]} files {Brief(files)}");
                    results.Add(Term.Tuple(group.Items[0], rows, files));
                    Require(host == Environment.CurrentDirectory);
                }
            }
            finally
            {
                vm.Send(owner.Pid, A(S.Done));
                Require(await owner.Completion.WaitAsync(TimeSpan.FromSeconds(S.Deadline)) is Atom { Name: S.Normal });
            }
            if (errors.Count > 0)
                throw new InvalidDataException($"{Failure} {errors.Count}{Environment.NewLine}" + string.Join(Environment.NewLine, errors));
            var actual = ExternalTermFormat.Encode(Term.Tuple(packet.Items[0], packet.Items[1], Cons.From(results)));
            Require(actual.AsSpan().SequenceEqual(fixture));
            Verify(vm, packet, image != null);

            return actual;
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async ValueTask<Term> Host(ProcessContext caller, TaskCompletionSource<Pid> ready)
    {
        try
        {
            foreach (string module in new[] { Supervisor, R.Server })
            {
                var reply = await caller.Runtime.Modules.Call(caller, module, Start);
                if (reply is not TupleTerm { Items: [Atom { Name: S.Ok }, Pid started] })
                    throw new InvalidDataException($"{Failure} {module} {Brief(reply)}");
                if (module == R.Server) ready.SetResult(started);
            }
            _ = await caller.ReceiveAsync(item => item is Atom { Name: S.Done } ? item : null);
        }
        catch (Exception fault)
        {
            ready.TrySetException(fault);
        }

        return Nil.Value;
    }

    private static Term Snapshot(DirectoryInfo folder)
    {
        var entries = new List<Term>();
        foreach (var file in folder.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            Require(file is FileInfo && !file.Attributes.HasFlag(FileAttributes.ReparsePoint));
            using var stream = File.Open(
                file.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            entries.Add(Term.Tuple(Term.String(file.Name), new BitString(bytes.ToArray())));
        }

        return Cons.From(entries);
    }

    private static async Task<Term> Run(
        ProcessRuntime vm,
        Pid registry,
        string folder,
        TupleTerm group,
        List<string> errors
    )
    {
        var path = Term.String(char.ToLowerInvariant(folder[0]) + folder[1..].Replace('\\', '/'));
        var rows = new List<Term>();
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            _ = await vm.Modules.Call(
                caller,
                R.Runtime,
                Flag,
                A(Trap),
                A(R.BooleanTrue)
            );
            Require(await vm.Modules.Call(
                caller,
                S.FileApi,
                S.Cwd,
                path
            ) is Atom { Name: S.Ok });
            var actor = new DiskServiceContract(caller, registry);
            foreach (var row in Cons.Items(group.Items[1]).Cast<TupleTerm>())
            {
                var command = (TupleTerm)row.Items[0];
                var actual = await actor.Observe(command);
                rows.Add(Term.Tuple(command, actual));
                if (!actual.Equals(row.Items[1]))
                    errors.Add($"{group.Items[0]} #{rows.Count} {Brief(command)} expected {Brief(row.Items[1])} got {Brief(actual)}");
            }
            Require(await vm.Modules.Call(caller, R.Log, All) is Nil);
        }
        );

        return Cons.From(rows);
    }

    private static string Brief(Term value)
    {
        var text = value.ToString() ?? string.Empty;

        return text[..Math.Min(text.Length, R.MaxDiagnosticLength)];
    }
}
