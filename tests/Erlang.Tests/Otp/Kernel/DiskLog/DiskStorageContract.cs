using System.Security.Cryptography;
using static Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class DiskStorageContract(ProcessContext context)
{
    internal static void Require(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> SelectionFor(byte[]? image)
    {
        foreach (var item in ZipContract.Selection(null))
            if (item.Module != Zip)
                yield return item;
        yield return image == null ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, image, Dependencies);
    }

    private static void Verify(ProcessRuntime vm, bool original, Term exports)
    {
        var chosen = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        var expected = Cons.Items(exports).Cast<TupleTerm>().Select(entry =>
            (((Atom)entry.Items[0]).Name, (int)((Integer)entry.Items[1]).Value)).ToHashSet();
        Require(expected.Count == Exports && expected.SetEquals(chosen.Exports.Where(item => item.Name != ModuleInfo)
            .Select(item => (item.Name, item.Arity))));
        Require(vm.LibrarySelection.Modules.All(item => item.RegistryImports.Count == 0));
        Require(vm.LibrarySelection.Modules.Where(item => item.Module != Module).All(item =>
            item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 == null));
        if (original)
            Require(chosen.Backend == RuntimeModuleBackend.Beam && chosen.InputSha256 == ImageDigest);
        else
        {
            Require(chosen.Backend == RuntimeModuleBackend.Managed && chosen.InputSha256 == null && chosen.ManagedAssemblies.Count != 0);
            vm.AssertManagedOnly();
        }
    }

    private static Term PathName(string name) => Term.String(char.ToLowerInvariant(name[0]) + name[1..].Replace('\\', '/'));

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image)
    {
        Require(OperatingSystem.IsWindows() && Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        if (image != null) Require(Convert.ToHexString(SHA256.HashData(image)) == ImageDigest);
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            AllowWorkingDirectoryChanges = true,
            AllowLocalFileWrites = true,
            StartDirectoryServer = true,
            AllowDirectoryCreation = true
        };
        var host = Environment.CurrentDirectory;
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(SelectionFor(image)), options, default);
            TupleTerm input;
            using (vm.EnterAtomScope()) input = (TupleTerm)ExternalTermFormat.Decode(fixture);
            Verify(vm, image != null, input.Items[0]);
            var scenarios = Cons.Items(input.Items[1]).Cast<TupleTerm>().ToArray();
            Require(scenarios.Length == Groups.Length && Counts.Sum() == Observations);
            var output = new List<Term>();
            var errors = new List<string>();
            int requests = 0;
            var signatures = new HashSet<(string Name, int Arity)>();
            for (int index = 0; index < scenarios.Length; index++)
            {
                var scenario = scenarios[index];
                Require(scenario.Items[0].Equals(Term.A(Groups[index])));
                Require(Cons.Items(scenario.Items[1]).Count() == Counts[index]);
                var folder = root.CreateSubdirectory(Groups[index]);
                Require(!folder.Attributes.HasFlag(FileAttributes.ReparsePoint) && folder.Parent!.FullName == root.FullName);
                var result = await RunGroup(
                    vm,
                    scenario,
                    PathName(folder.FullName),
                    signatures,
                    errors
                );
                requests += Cons.Items(result.Items[2]).Count();
                output.Add(result);
                Require(host == Environment.CurrentDirectory);
            }
            if (errors.Count != 0)
                throw new InvalidDataException($"{Failure} {errors.Count}/{Observations}{Environment.NewLine}" + string.Join(Environment.NewLine, errors));
            Require(signatures.Count == Exports && requests == Events);
            var actual = ExternalTermFormat.Encode(Term.Tuple(input.Items[0], Cons.From(output)));
            Require(actual.AsSpan().SequenceEqual(fixture));
            if (image == null) vm.AssertManagedOnly();

            return actual;
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task<TupleTerm> RunGroup(
        ProcessRuntime vm,
        TupleTerm scenario,
        Term path,
        HashSet<(string Name, int Arity)> signatures,
        List<string> errors
    )
    {
        var events = new List<Term>();
        var device = vm.Spawn(async leader =>
        {
            while (true)
            {
                var packet = await leader.ReceiveAsync(message => message);
                if (packet is Atom { Name: Done }) return Nil.Value;
                if (packet is not TupleTerm { Items: [Atom { Name: Request }, Pid from, var tag, TupleTerm request] })
                    throw new InvalidDataException(Failure);
                Require(request.Items is [Atom { Name: Put }, Atom { Name: Unicode }, Atom { Name: Library }, Atom { Name: Format }, _]);
                events.Add(ExternalTermFormat.Decode(ExternalTermFormat.Encode(request)));
                vm.Send(from, Term.Tuple(Term.A(Reply), tag, Term.A(Ok)));
            }
        });
        var rows = new List<Term>();
        try
        {
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                Require(vm.SetGroupLeader(device.Pid, caller.Self));
                Require(await vm.Modules.Call(
                    caller,
                    FileApi,
                    Cwd,
                    path
                ) is Atom { Name: Ok });
                var commands = new DiskStorageContract(caller);
                foreach (var entry in Cons.Items(scenario.Items[1]).Cast<TupleTerm>())
                {
                    var command = (TupleTerm)entry.Items[0];
                    var result = await commands.Observe(command, signatures);
                    rows.Add(Term.Tuple(command, result));
                    if (!result.Equals(entry.Items[1]))
                        errors.Add($"{scenario.Items[0]} #{rows.Count} {Brief(command)} expected {Brief(entry.Items[1])} got {Brief(result)}");
                }
            }
            );
        }
        finally
        {
            vm.Send(device.Pid, Term.A(Done));
            Require(await device.Completion.WaitAsync(TimeSpan.FromSeconds(Deadline)) is Atom { Name: Normal });
        }
        var messages = Cons.From(events);
        if (!messages.Equals(scenario.Items[2])) errors.Add($"{scenario.Items[0]} {Request} {Brief(messages)}");

        return Term.Tuple(scenario.Items[0], Cons.From(rows), messages);
    }

    private static string Brief(Term value)
    {
        var text = value.ToString() ?? string.Empty;

        return text[..Math.Min(text.Length, 240)];
    }
}
