using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using R = Erlang.Tests.DiskReaderNames;
using D = Erlang.Tests.DiskServiceNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal sealed partial class SafeSupervisorContract
{
    private readonly ProcessContext context;
    private readonly Term descriptor;
    private readonly Dictionary<string, Pid> processes = new(StringComparer.Ordinal);
    private readonly Dictionary<Pid, string> labels = new();
    private readonly Dictionary<string, ReferenceTerm> monitors = new(StringComparer.Ordinal);

    internal SafeSupervisorContract(ProcessContext context, Term descriptor)
    {
        this.context = context;
        this.descriptor = descriptor;
        Remember(Client, context.Self);
    }

    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        foreach (var item in DiskServiceContract.SelectionFor(image))
            yield return item.Module == Init ? RuntimeModuleSelection.ManagedInitArguments() : item;
        yield return RuntimeModuleSelection.ManagedApplicationEnvironment();
        yield return RuntimeModuleSelection.ManagedKernelSafe();
    }

    private static void Verify(ProcessRuntime vm, bool linked)
    {
        int originals = 0;
        foreach (var module in vm.LibrarySelection.Modules)
        {
            Require(module.RegistryImports.Count == 0);
            var hash = module.Module == D.Supervisor ? D.ImageDigest : R.Images.GetValueOrDefault(module.Module);
            if (linked && hash != null)
            {
                Require(module.Backend == RuntimeModuleBackend.Beam && module.InputSha256 == hash);
                originals++;
            }
            else
                Require(module.Backend == RuntimeModuleBackend.Managed && module.InputSha256 == null);
            if (module.Module is Controller or Kernel)
            {
                Require(module.ManagedAssemblies.Count != 0);
                var functions = module.Exports.Where(item => item.Name != S.ModuleInfo)
                    .Select(item => (item.Name, item.Arity)).ToHashSet();
                Require(functions.Count == (module.Module == Kernel ? KernelExports : ControllerExports));
                if (module.Module == Kernel) Require(functions.SetEquals([(Init, 1), (Stop, 1)]));
                else Require(functions.Contains((Start, 1)) && !functions.Contains((StartApplication, 2)));
            }
        }
        if (linked) Require(originals == R.Images.Count + 1);
        else vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(string mode, byte[] input, Func<string, byte[]>? image)
    {
        var (digest, expectedRows) = mode switch
        {
            EnvironmentCase => (EnvironmentDigest, EnvironmentRows),
            ControllerCase => (ControllerDigest, ControllerRows),
            OwnersCase => (OwnersDigest, OwnersRows),
            _ => throw new InvalidDataException(Failure)
        };
        Require(OperatingSystem.IsWindows() && Convert.ToHexString(SHA256.HashData(input)) == digest);
        Require(mode == OwnersCase || image == null);
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = mode == OwnersCase,
            StartDirectoryServer = mode == OwnersCase,
            AllowWorkingDirectoryChanges = mode == OwnersCase,
            AllowLocalFileWrites = mode == OwnersCase
        };
        var host = Environment.CurrentDirectory;
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            Require(!root.Attributes.HasFlag(FileAttributes.ReparsePoint));
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
            TupleTerm packet;
            using (vm.EnterAtomScope()) packet = (TupleTerm)ExternalTermFormat.Decode(input);
            Require(packet.Items is [TupleTerm { Items: [Atom { Name: Application }, Atom { Name: Kernel }, _] }, _, _, _]);
            Verify(vm, image != null);
            var rows = Cons.Items(packet.Items[2]).Cast<TupleTerm>().ToArray();
            Require(rows.Length == expectedRows);
            var actual = new List<Term>();
            var calls = new HashSet<Term>();
            var errors = new List<string>();
            await OsContract.Exercise(
                vm,
                async caller =>
                {
                    var probe = new SafeSupervisorContract(caller, packet.Items[0]);
                    await probe.Prepare(mode, root.FullName);
                    foreach (var row in rows)
                    {
                        var command = (TupleTerm)row.Items[0];
                        if (command.Items[0] is not Atom { Name: CheckCommand })
                            calls.Add(T(command.Items[0], command.Items[1], I(Cons.Items(command.Items[2]).Count())));
                        var observed = await probe.Observe(command);
                        actual.Add(T(command, observed));
                        if (!observed.Equals(row.Items[1]))
                            errors.Add($"{mode} #{actual.Count} {Brief(command)} expected {Brief(row.Items[1])} got {Brief(observed)}");
                    }
                    await probe.Cleanup(mode);
                }
            );
            Require(calls.SetEquals(Cons.Items(packet.Items[1])));
            var files = Snapshot(root);
            if (!files.Equals(packet.Items[3])) errors.Add($"{mode} files {Brief(files)}");
            if (errors.Count > 0)
                throw new InvalidDataException($"{Failure} {errors.Count}{Environment.NewLine}" + string.Join(Environment.NewLine, errors));
            Require(host == Environment.CurrentDirectory);
            Verify(vm, image != null);
            var encoded = ExternalTermFormat.Encode(T(
                packet.Items[0],
                packet.Items[1],
                Cons.From(actual),
                files
            ));
            Require(encoded.AsSpan().SequenceEqual(input));

            return encoded;
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static string Brief(Term value)
    {
        var text = value.ToString() ?? string.Empty;

        return text[..Math.Min(text.Length, R.MaxDiagnosticLength)];
    }

    private static Term Snapshot(DirectoryInfo root)
    {
        var files = new List<Term>();
        foreach (var entry in root.EnumerateFileSystemInfos().OrderBy(file => file.Name, StringComparer.Ordinal))
        {
            Require(entry is FileInfo && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint));
            using var stream = File.Open(
                entry.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            files.Add(T(Term.String(entry.Name), new BitString(bytes.ToArray())));
        }

        return Cons.From(files);
    }
}
