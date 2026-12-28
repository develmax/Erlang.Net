using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;
using L = Erlang.Tests.IoTextNames;

namespace Erlang.Tests;

internal static partial class IoTextContract
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{L.Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> ManagedSelection(bool scanOnly = false)
    {
        yield return RuntimeModuleSelection.Managed(Runtime);
        yield return RuntimeModuleSelection.Managed(Lists);
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(L.UnicodeUtil);
        yield return RuntimeModuleSelection.Managed(Unicode, [Lists, L.UnicodeUtil]);
        yield return RuntimeModuleSelection.Managed(Text, [Runtime, Lists, Unicode, L.UnicodeUtil]);
        yield return scanOnly ? RuntimeModuleSelection.ManagedIoLibScan() : RuntimeModuleSelection.ManagedIoLibText();
        yield return scanOnly ? RuntimeModuleSelection.ManagedIoLibFormatScan() : RuntimeModuleSelection.ManagedIoLibFormatText();
    }

    // Use the same pinned Erlang dependencies as the archive contracts.
    // Only the linked comparison can consume these image registrations.
    private static IEnumerable<RuntimeModuleSelection> Originals(BootFileSet origins, Func<string, byte[]> image)
    {
        foreach (var item in BootFileServer.Selection(origins, image, true)) yield return item;
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Io, image(Io), [Runtime, Library, Network, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Features, image(Features),
            [BootFileNames.Code, Runtime, Startup, Library, Lists, Maps, Os, Persistent, Proplists, Text]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Scan, image(Scan),
            [Features, Runtime, Library, Lists, Proplists, Text]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(
            Preprocessor,
            image(Preprocessor),
            [BootFileNames.Code, Features, Scan, Runtime, FileApi, Filename, Io, Library, Lists, Maps, Os, Proplists, Text, Unicode]
        );
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Pretty, image(Pretty),
            [Binary, Preprocessor, Runtime, Io, Library, Lists, Maps, Text, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Library, image(Library),
            [BootFileNames.Code, Preprocessor, Scan, Runtime, Io, Formatter, Pretty, Lists, Maps, Text, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Formatter, image(Formatter),
            [Binary, Runtime, Library, Pretty, Lists, Text, Unicode]);
    }

    private static void Verify(ProcessRuntime vm, bool managed)
    {
        if (managed)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item =>
                item.RegistryImports.Count == 0 && item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 == null));
        }
        else
        {
            foreach (var (module, hash) in Images.Where(pair => pair.Key != Module))
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == module)
                    is { Backend: RuntimeModuleBackend.Beam, InputSha256: var recorded } && recorded == hash);
        }
        foreach (var module in new[] { Library, Formatter })
        {
            var item = vm.LibrarySelection.Modules.Single(row => row.Module == module);
            var expected = module == Library ? L.LibraryExports : L.FormatterExports;
            var functions = item.Exports.Where(fn => fn.Name != ModuleInfo).Select(fn => (fn.Name, fn.Arity)).ToHashSet();
            Require(managed ? functions.SetEquals(expected) && item.ManagedAssemblies.Count > 0 : functions.IsSupersetOf(expected));
        }
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == L.Digest);
        using var origins = image == null ? null : new BootFileSet();
        var modules = image == null ? ManagedSelection() : Originals(origins!, image);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null, StartLocalFileServer = image != null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules), options, default);
        Verify(vm, image == null);
        byte[]? result = null;
        if (origins == null) result = await Observe(vm, fixture);
        else
        {
            await BootFileServer.WithOwner(vm, origins, async () => result = await Observe(vm, fixture));
            origins.Verify();
        }
        Verify(vm, image == null);

        return result!;
    }

    private static async Task<byte[]> Observe(ProcessRuntime vm, byte[] fixture)
    {
        Term source;
        using (vm.EnterAtomScope()) source = ExternalTermFormat.Decode(fixture);
        var groups = Cons.Items(source).Cast<TupleTerm>().ToArray();
        Require(groups.Length == L.Groups.Length);
        var output = new List<Term>();
        var diagnostics = new List<string>();
        int count = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            var entries = Cons.Items(group.Items[1]).Cast<TupleTerm>().ToArray();
            Require(group.Items[0].Equals(Term.A(L.Groups[i].Name)) && entries.Length == L.Groups[i].Count);
            var rows = new List<Term>();
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                foreach (var entry in entries)
                {
                    count++;
                    var command = (TupleTerm)entry.Items[0];
                    var actual = await Evaluate(caller, command);
                    if (!actual.Equals(entry.Items[1]))
                        diagnostics.Add($"{count} {Brief(command)} returned {Brief(actual)} expected {Brief(entry.Items[1])}");
                    rows.Add(Term.Tuple(command, actual));
                }
            }
            );
            output.Add(Term.Tuple(group.Items[0], Cons.From(rows)));
        }
        Require(count == L.Total);
        if (diagnostics.Count != 0)
            throw new InvalidDataException($"{L.Failure} {diagnostics.Count}/{count}{Environment.NewLine}" +
                string.Join(Environment.NewLine, diagnostics.Take(L.MaxDiagnostics)));
        // Input maps keep the physical order of each VM. Check the complete
        // packet against its unmodified local round trip and independently
        // compare all replies with their original OTP bytes.
        Require(ExternalTermFormat.Encode(Cons.From(output)).AsSpan().SequenceEqual(ExternalTermFormat.Encode(source)));
        var responses = Cons.From(output.Cast<TupleTerm>().Select(group =>
            (Term)Term.Tuple(group.Items[0], Cons.From(Cons.Items(group.Items[1]).Cast<TupleTerm>().Select(row => row.Items[1])))));
        byte[]? bytes = null;
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var encoded = await vm.Modules.Call(
                caller,
                Runtime,
                EncodeEtf,
                responses,
                Term.List(Term.Tuple(Term.A(MinorVersion), Term.I(2)))
            );
            bytes = ((BitString)encoded).ToArray();
        }
        );
        Require(Convert.ToHexString(SHA256.HashData(bytes!)) == L.ResultsDigest);

        return bytes!;
    }

    private static string Brief(Term term)
    {
        var value = term.ToString() ?? string.Empty;

        return value[..Math.Min(value.Length, L.Clip)];
    }

    private static async ValueTask<Term> Evaluate(ProcessContext caller, TupleTerm command)
    {
        if (command.Items is not [Atom { Name: Library or Formatter } module, Atom function, var arguments])
            throw new InvalidDataException(L.Failure);
        try
        {
            Term result = await caller.Runtime.Modules.Call(
                caller,
                module.Name,
                function.Name,
                Cons.Items(arguments).ToArray()
            );
            if (result is not Nil and not Cons) return Term.Tuple(Term.A(Ok), result);
            var bytes = await caller.Runtime.Modules.Call(
                caller,
                Unicode,
                L.Convert,
                result
            );

            return Term.Tuple(Term.A(Ok), result, bytes);
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(error.ExceptionClass), error.Reason);
        }
    }
}
