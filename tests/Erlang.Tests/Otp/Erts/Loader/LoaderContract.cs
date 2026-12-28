using System.Security.Cryptography;
using static Erlang.Tests.LoaderContractNames;

namespace Erlang.Tests;

internal sealed partial class LoaderContract(ProcessContext caller, string root, Term files)
{
    private Term state = Nil.Value;
    private TupleTerm? containerInfo;
    private static Term OkValue => Term.A(Ok);

    private static Term Bool(bool value) => Term.A(value ? True : False);

    private static Term Success(Term item) => Term.Tuple(OkValue, item);

    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(byte[]? image)
    {
        foreach (var item in LocalFileContract.Selection(null))
            yield return item.Module == Startup ? RuntimeModuleSelection.ManagedLoaderInit() : item;
        yield return RuntimeModuleSelection.Managed(Zlib, [Runtime]);
        yield return RuntimeModuleSelection.Managed(PrimZip, [Runtime, PrimFile, Zlib]);
        yield return image == null ? RuntimeModuleSelection.ManagedLocalArchiveLoader()
            : RuntimeModuleSelection.BeamWithRegistryImports(Module, image, Dependencies);
    }

    private static void Validate(ProcessRuntime vm, bool original, Term functions)
    {
        var exports = Cons.Items(functions).Cast<TupleTerm>().Select(pair =>
            (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var selection = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(exports.Count == Exports && exports.SetEquals(selection.Exports.Where(item => item.Name != ModuleInfo)
            .Select(item => (item.Name, item.Arity))));
        Require(vm.LibrarySelection.Modules.Where(item => !original || item.Module != Module).All(item =>
            item.Backend == RuntimeModuleBackend.Managed && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        if (original)
            Require(selection.Backend == RuntimeModuleBackend.Beam && selection.InputSha256 == ImageDigest
                && selection.RegistryImports.SequenceEqual([Network]));
        else
        {
            Require(selection.ManagedAssemblies.Count > 0);
            vm.AssertManagedOnly();
        }
    }

    private static string PathName(string path) => char.ToLowerInvariant(path[0]) + path[1..].Replace('\\', '/');

    private static void Prepare(DirectoryInfo folder, Term entries)
    {
        Require(!folder.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Require(!folder.CreateSubdirectory(Modules).Attributes.HasFlag(FileAttributes.ReparsePoint));
        var data = Cons.Items(entries).Cast<TupleTerm>().ToArray();
        Require(data.Length == Inputs.Length);
        for (int index = 0; index < data.Length; ++index)
        {
            Require(data[index].Items[0].Equals(Term.String(Inputs[index])));
            string path = Path.GetFullPath(Path.Combine(folder.FullName, Inputs[index]));
            Require(path.StartsWith(folder.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            using var stream = File.Open(path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(((BitString)data[index].Items[1]).ToArray());
        }
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image, LoaderContractPart? part = null)
    {
        Require(OperatingSystem.IsWindows() && Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var host = Environment.CurrentDirectory;
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            AllowWorkingDirectoryChanges = true
        };
        var root = Directory.CreateTempSubdirectory(RootPrefix);
        try
        {
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection(Selection(image)), options, default);
            TupleTerm input;
            using (vm.EnterAtomScope()) input = (TupleTerm)ExternalTermFormat.Decode(fixture);
            Validate(vm, image != null, input.Items[0]);
            var scenarios = Cons.Items(input.Items[2]).Cast<TupleTerm>().ToArray();
            LoaderContractPart.Check(scenarios);
            var selected = part == null ? scenarios : scenarios.Where(part.Includes).ToArray();
            Prepare(root, input.Items[1]);
            var groups = new List<Term>();
            var failed = new List<string>();
            var path = PathName(root.FullName);
            int count = 0;
            Pid? loader = null;
            await OsContract.Exercise(
                vm,
                async context =>
            {
                var test = new LoaderContract(context, path, input.Items[1]);
                loader = await test.Boot();
                foreach (TupleTerm scenario in selected)
                {
                    if (scenario.Items[0] is Atom { Name: RawGroup or DirectGroup })
                        await test.SnapshotContainer();
                    var rows = new List<Term>();
                    foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                    {
                        var observed = await test.Observe(row.Items[0]);
                        ++count;
                        if (!observed.Equals(row.Items[1]))
                            failed.Add($"{count} {scenario.Items[0]} {rows.Count + 1} expected {Brief(row.Items[1])}, got {Brief(observed)}");
                        rows.Add(Term.Tuple(row.Items[0], observed));
                    }
                    groups.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
                }
                if (selected.Any(group => group.Items[0] is Atom { Name: RawGroup })) await test.Reports();
            }
            );
            if (failed.Count != 0)
                throw new InvalidDataException($"{Failure} {failed.Count}/{count}{Environment.NewLine}" + string.Join(Environment.NewLine, failed));
            await CheckExit(vm, loader!);
            Require(groups.Count == selected.Length && count == (part?.Observations ?? Count) && host == Environment.CurrentDirectory);
            var result = ExternalTermFormat.Encode(Term.Tuple(input.Items[0], input.Items[1], Cons.From(groups)));
            var expected = part == null ? fixture
                : ExternalTermFormat.Encode(Term.Tuple(input.Items[0], input.Items[1], Cons.From(selected)));
            Require(result.AsSpan().SequenceEqual(expected));
            if (image == null) vm.AssertManagedOnly();

            return result;
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static string Brief(Term value)
    {
        var text = value.ToString() ?? string.Empty;

        return text[..Math.Min(text.Length, 240)];
    }

    private ValueTask<Term> Invoke(string module, string function, params Term[] args)
        => caller.Runtime.Modules.Call(
            caller,
            module,
            function,
            args
        );

    private ValueTask<Term> Call(string function, params Term[] args) => Invoke(Module, function, args);

    private async ValueTask<Term> Observe(Term command)
    {
        try
        {
            return Term.Tuple(Term.A(Returned), await Probe(command));
        }
        catch (ErlangException error)
        {
            if (error.ExceptionClass == Error && error.Reason is Atom { Name: Clause }
                && error.StackTraceTerm is Cons
                { Head: TupleTerm { Items: [Atom { Name: Module }, var operation, var arguments, _] } }
                && arguments is Cons or Nil)
                return Term.Tuple(
                    Term.A(Raised),
                    Term.A(Error),
                    error.Reason,
                    operation,
                    Term.I(Cons.Items(arguments).Count())
                );

            return Term.Tuple(Term.A(Raised), Term.A(error.ExceptionClass), error.Reason);
        }
    }
}
