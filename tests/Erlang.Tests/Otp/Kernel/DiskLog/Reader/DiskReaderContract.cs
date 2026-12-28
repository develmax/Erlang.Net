using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskReaderContract(ProcessContext context)
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> SelectionFor(Func<string, byte[]>? image)
    {
        byte[] Original(string name)
        {
            byte[] bytes = image!(name);
            Require(Convert.ToHexString(SHA256.HashData(bytes)) == Images[name]);

            return bytes;
        }

        foreach (var item in DiskStorageContract.SelectionFor(image == null ? null : Original(S.Module)))
        {
            yield return item.Module switch
            {
                S.Library => RuntimeModuleSelection.ManagedIoLibText(),
                Formatter => RuntimeModuleSelection.ManagedIoLibFormatText(),
                _ => item
            };
        }
        yield return RuntimeModuleSelection.Managed(Ets);
        if (image == null)
        {
            yield return RuntimeModuleSelection.ManagedDiskLogLookup();
            yield return RuntimeModuleSelection.ManagedDiskLogReader();
            yield return RuntimeModuleSelection.Managed(Reader, ReaderDependencies);
            yield break;
        }
        yield return RuntimeModuleSelection.Managed(ProcLib);
        yield return RuntimeModuleSelection.Managed(Sys);
        yield return RuntimeModuleSelection.Managed(Supervisor);
        yield return RuntimeModuleSelection.Beam(Server, Original(Server), ServerDependencies);
        yield return RuntimeModuleSelection.Beam(Log, Original(Log), LogDependencies);
        yield return RuntimeModuleSelection.Beam(Reader, Original(Reader), ReaderDependencies);
    }

    private static void Verify(ProcessRuntime vm, Term signatures, bool original)
    {
        var calls = Cons.Items(signatures).Cast<TupleTerm>().Select(row => (
            Module: ((Atom)row.Items[0]).Name,
            Function: ((Atom)row.Items[1]).Name,
            Arity: (int)((Integer)row.Items[2]).Value
        )).ToHashSet();
        Require(calls.Count == Calls);
        foreach (var item in vm.LibrarySelection.Modules)
        {
            Require(item.RegistryImports.Count == 0);
            if (original && Images.TryGetValue(item.Module, out string? digest))
                Require(item.Backend == RuntimeModuleBackend.Beam && item.InputSha256 == digest);
            else
                Require(item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 == null);
        }
        foreach (var profile in new[] { Reader, Server, Log })
        {
            var entry = vm.LibrarySelection.Modules.Single(item => item.Module == profile);
            var exports = entry.Exports.Where(item => item.Name != S.ModuleInfo)
                .Select(item => (profile, item.Name, item.Arity)).ToHashSet();
            var expected = calls.Where(item => item.Module == profile).ToHashSet();
            Require(!original || profile == Reader ? exports.SetEquals(expected) : exports.IsSupersetOf(expected));
            if (!original) Require(entry.ManagedAssemblies.Count > 0);
        }
        if (!original) vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(OperatingSystem.IsWindows() && Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true,
            AllowWorkingDirectoryChanges = true
        };
        var host = Environment.CurrentDirectory;
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
            var choices = new RuntimeLibrarySelection(SelectionFor(image));
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(choices, options, default);
            TupleTerm packet;
            using (vm.EnterAtomScope()) packet = (TupleTerm)ExternalTermFormat.Decode(fixture);
            Verify(vm, packet.Items[0], image != null);
            var groups = Cons.Items(packet.Items[1]).Cast<TupleTerm>().ToArray();
            Require(groups.Length == Groups.Length && Groups.Sum(item => item.Count) == Messages);
            var results = new List<Term>();
            var errors = new List<string>();
            for (int i = 0; i < groups.Length; i++)
            {
                var group = groups[i];
                Require(group.Items[0].Equals(A(Groups[i].Name)));
                Require(Cons.Items(group.Items[2]).Count() == Groups[i].Count);
                var folder = root.CreateSubdirectory(Groups[i].Name);
                Require(!folder.Attributes.HasFlag(FileAttributes.ReparsePoint) && folder.Parent!.FullName == root.FullName);
                Files(folder, group.Items[1], true);
                results.Add(await Run(
                    vm,
                    folder.FullName,
                    group,
                    errors
                ));
                Files(folder, group.Items[1], false);
                Require(host == Environment.CurrentDirectory);
            }
            if (errors.Count != 0)
                throw new InvalidDataException($"{Failure} {errors.Count}/{Messages}{Environment.NewLine}" +
                                               string.Join(Environment.NewLine, errors));
            var actual = ExternalTermFormat.Encode(Term.Tuple(packet.Items[0], Cons.From(results)));
            Require(actual.AsSpan().SequenceEqual(fixture));
            Verify(vm, packet.Items[0], image != null);

            return actual;
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task<TupleTerm> Run(
        ProcessRuntime vm,
        string folder,
        TupleTerm scenario,
        List<string> errors
    )
    {
        var path = Term.String(char.ToLowerInvariant(folder[0]) + folder[1..].Replace('\\', '/'));
        var rows = new List<Term>();
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            Require(await vm.Modules.Call(
                caller,
                S.FileApi,
                S.Cwd,
                path
            ) is Atom { Name: S.Ok });
            var owner = new DiskReaderContract(caller);
            foreach (var row in Cons.Items(scenario.Items[2]).Cast<TupleTerm>())
            {
                var command = (TupleTerm)row.Items[0];
                var actual = await owner.Observe(command);
                rows.Add(Term.Tuple(command, actual));
                if (!actual.Equals(row.Items[1]))
                    errors.Add($"{scenario.Items[0]} #{rows.Count} {Brief(command)} expected {Brief(row.Items[1])} got {Brief(actual)}");
            }
            Require(owner.peer == null);
            if (scenario.Items[0] is Atom { Name: Abandoned }
                && vm.LibrarySelection.Modules.Single(item => item.Module == Reader).Backend == RuntimeModuleBackend.Managed)
            {
                // The last file was empty and not returned. The reader must
                // release it even while the caller is still alive.
                Files(new DirectoryInfo(folder), scenario.Items[1], false);
            }
        }
        );

        return Term.Tuple(scenario.Items[0], scenario.Items[1], Cons.From(rows));
    }

    private static string Brief(Term value)
    {
        var text = value.ToString() ?? string.Empty;

        return text[..Math.Min(text.Length, MaxDiagnosticLength)];
    }
}
