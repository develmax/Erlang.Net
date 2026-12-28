using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;
using FileSupport = Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract(ProcessContext context, TupleTerm data, string directory)
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        foreach (var item in CompressedFileContract.Selection(null))
        {
            if (item.Module == Startup && image != null)
                yield return RuntimeModuleSelection.ManagedInitArguments();
            else if (item.Module != Io)
                yield return item;
            else if (image == null)
                yield return RuntimeModuleSelection.ManagedArchiveIoRequests();
            else
                yield return RuntimeModuleSelection.BeamWithRegistryImports(Io, image(Io), [Runtime, Library, Network, Unicode]);
        }
        yield return RuntimeModuleSelection.Managed(Ram, [Runtime, FileApi, Lists]);
        yield return RuntimeModuleSelection.Managed(Calendar, [Runtime, Lists, Proplists]);
        yield return RuntimeModuleSelection.Managed(PosixModule, [Runtime]);
        yield return RuntimeModuleSelection.ManagedLocalLogger();
        yield return RuntimeModuleSelection.Managed(ErrorLogger, [Runtime, Logger, Library]);
        yield return RuntimeModuleSelection.Managed(Ordsets, [Runtime, Lists]);
        yield return RuntimeModuleSelection.Managed(FileSupport.Sets, [Runtime, Lists, Maps]);
        yield return RuntimeModuleSelection.Managed(FileSupport.GbSets, [Runtime, Lists, Ordsets]);
        yield return RuntimeModuleSelection.Managed(FileSupport.Loader, FileSupport.LoaderDependencies);
        yield return RuntimeModuleSelection.Managed(FileSupport.Re, FileSupport.RegexDependencies);
        yield return RuntimeModuleSelection.Managed(Filelib, FileSupport.Dependencies);
        if (image == null)
        {
            yield return RuntimeModuleSelection.ManagedIoLibFormatScan();
            yield return RuntimeModuleSelection.ManagedIoLibScan();
            yield return RuntimeModuleSelection.Managed(Module, Dependencies);
            yield break;
        }
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Features, image(Features),
            [Runtime, Startup, Library, Lists, Maps, Os, Persistent, Proplists, Text]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Scan, image(Scan),
            [Features, Runtime, Library, Lists, Proplists, Text]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(
            Preprocessor,
            image(Preprocessor),
            [Features, Scan, Runtime, FileApi, Filename, Io, Library, Lists, Maps, Os, Proplists, Text, Unicode]
        );
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Pretty, image(Pretty),
            [Binary, Preprocessor, Runtime, Io, Library, Lists, Maps, Text, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Library, image(Library),
            [Preprocessor, Scan, Runtime, Io, Formatter, Pretty, Lists, Maps, Text, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Formatter, image(Formatter),
            [Binary, Runtime, Library, Pretty, Lists, Text, Unicode]);
        yield return RuntimeModuleSelection.Beam(Module, image(Module), Imports);
    }

    private static void Validate(ProcessRuntime vm, bool linked, Term functions)
    {
        var exports = Cons.Items(functions).Cast<TupleTerm>().Select(pair =>
            (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var selected = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(exports.Count == Exports && exports.SetEquals(selected.Exports.Where(item => item.Name != ModuleInfo)
            .Select(item => (item.Name, item.Arity))));
        Require(selected.RegistryImports.Count == 0);
        Require(vm.LibrarySelection.Modules.Where(item => !linked || !Images.ContainsKey(item.Module)).All(item =>
            item.Backend == RuntimeModuleBackend.Managed && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        if (!linked)
        {
            vm.AssertManagedOnly();
            Require(selected.ManagedAssemblies.Count > 0);
        }
        else
        {
            foreach (var (name, digest) in Images)
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == name) is
                { Backend: RuntimeModuleBackend.Beam, InputSha256: var hash } && hash == digest);
        }
    }

    internal static Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image, TarContractPart? part = null)
        => Run(
            fixture,
            image,
            part,
            null,
            null
        );

    private static async Task<byte[]> Run(
        byte[] fixture,
        Func<string, byte[]>? image,
        TarContractPart? part,
        MapComparison? order,
        byte[]? priorCommand
    )
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var selection = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true,
            AllowDirectoryCreation = true,
            AllowLocalFileWrites = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        if (priorCommand != null) _ = await MapCommand(vm, priorCommand);
        TupleTerm input;
        using (vm.EnterAtomScope()) input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        Validate(vm, image != null, input.Items[0]);
        var scenarios = Cons.Items(input.Items[2]).Cast<TupleTerm>().ToArray();
        TarContractPart.Validate(scenarios);
        var chosen = part == null ? scenarios : scenarios.Where(part.Includes).ToArray();
        var groups = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        foreach (TupleTerm scenario in chosen)
        {
            var name = ((Atom)scenario.Items[0]).Name;
            var rows = new List<Term>();
            var root = Directory.CreateTempSubdirectory(Root);
            try
            {
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    var contract = new TarContract(caller, (TupleTerm)input.Items[1], root.FullName);
                    foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                    {
                        Term key = row.Items[0];
                        Term actual = await Observe(() => contract.Probe(name, key));
                        ++count;
                        bool verified = order != null && await order.Check(
                            caller,
                            key,
                            row.Items[1],
                            actual
                        );
                        if (!verified && !actual.Equals(row.Items[1]))
                            failures.Add($"{name} {rows.Count + 1} {Difference(row.Items[1], actual)}");
                        rows.Add(Term.Tuple(key, actual));
                    }
                }
                );
            }
            finally
            {
                root.Delete(true);
            }
            groups.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
        }
        if (failures.Count > 0)
            throw new InvalidDataException($"{Failure}{Environment.NewLine}" + string.Join(Environment.NewLine, failures));
        // The input includes map keys whose physical order belongs to this VM.
        // Encode through the selected Erlang primitive, with the oracle's ETF version.
        byte[] result = await Encode(vm, Term.Tuple(input.Items[0], input.Items[1], Cons.From(groups)));
        var expected = part == null ? fixture : await Encode(vm, Term.Tuple(
            input.Items[0],
            input.Items[1],
            Cons.From(chosen)
        ));
        Require(count == (part?.Observations ?? Count) && groups.Count == (part?.Names.Length ?? Groups));
        if (order == null) Require(result.AsSpan().SequenceEqual(expected));
        else await order.Verify(vm, result, expected);
        if (image == null) vm.AssertManagedOnly();

        return result;
    }

    private static async Task<byte[]> Encode(ProcessRuntime vm, Term value)
    {
        byte[]? bytes = null;
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var data = await vm.Modules.Call(
                caller,
                Runtime,
                EncodeEtf,
                value,
                Term.List(Term.Tuple(Term.A(MinorVersion), Term.I(2)))
            );
            bytes = ((BitString)data).ToArray();
        }
        );

        return bytes ?? throw new InvalidDataException(Failure);
    }

    private static string Difference(Term expected, Term actual)
    {
        var left = ExternalTermFormat.Encode(expected);
        var right = ExternalTermFormat.Encode(actual);
        int offset = 0;
        while (offset < Math.Min(left.Length, right.Length) && left[offset] == right[offset]) ++offset;

        string Prefix(byte[] bytes)
            => Convert.ToHexString(bytes.AsSpan(offset, Math.Min(16, bytes.Length - offset)));

        return $"ETF byte {offset} expected {Prefix(left)} got {Prefix(right)} ({left.Length} vs {right.Length} bytes)"
            + $" expected {Show(expected)}, got {Show(actual)}";
    }

    private static string Show(Term value)
    {
        string full = value.ToString() ?? string.Empty;

        return full.Length > 280 ? full[..280] : full;
    }

    private Term SampleData => data.Items[0];

    private Term Metadata => data.Items[3];

    private ValueTask<Term> Call(string function, params Term[] args) => Invoke(Module, function, args);

    private ValueTask<Term> FileCall(string function, params Term[] args) => Invoke(FileApi, function, args);

    private ValueTask<Term> Invoke(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private static Term Success(Term value) => Term.Tuple(Term.A(Ok), value);

    private static Term FailureValue(string reason) => Term.Tuple(Term.A(Error), Term.A(reason));

    private static Term Unwrap(Term result)
        => result is TupleTerm { Items: [Atom { Name: Ok }, var value] } ? value : throw new InvalidDataException(result.ToString());

    private static async ValueTask<Term> Observe(Func<ValueTask<Term>> action)
    {
        try
        {
            return Term.Tuple(Term.A(Returned), await action());
        }
        catch (ErlangException failure)
        {
            if (failure.ExceptionClass == Error && failure.Reason is Atom { Name: Clause }
                && failure.StackTraceTerm is Cons
                {
                    Head: TupleTerm { Items: [Atom { Name: Module }, var operation, var args, var location] }
                })
                return Term.Tuple(
                    Term.A(Raised),
                    Term.A(Error),
                    failure.Reason,
                    Term.Tuple(operation, args, location)
                );

            return Term.Tuple(Term.A(Raised), Term.A(failure.ExceptionClass), failure.Reason);
        }
    }
}
