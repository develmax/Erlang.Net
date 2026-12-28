using System.Security.Cryptography;
using static Erlang.Tests.ZipContractNames;
using FileSupport = Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract(ProcessContext context, BitString sample, Term files)
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        foreach (var item in LocalFileContract.Selection(null))
        {
            if (item.Module != Io)
                yield return item;
            else if (image == null)
                yield return RuntimeModuleSelection.ManagedArchiveIoRequests();
            else
                yield return RuntimeModuleSelection.BeamWithRegistryImports(Io, image(Io), [Runtime, Library, Network, Unicode]);
        }
        yield return RuntimeModuleSelection.Managed(Zlib, [Runtime]);
        yield return RuntimeModuleSelection.Managed(Calendar, [Runtime, Lists, Proplists]);
        yield return RuntimeModuleSelection.ManagedLocalLogger();
        yield return RuntimeModuleSelection.Managed(ErrorLogger, [Runtime, Logger, Library]);
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(FileSupport.Ordsets, [Runtime, Lists]);
        yield return RuntimeModuleSelection.Managed(FileSupport.Sets, [Runtime, Lists, Maps]);
        yield return RuntimeModuleSelection.Managed(FileSupport.GbSets, [Runtime, Lists, FileSupport.Ordsets]);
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
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Library, image(Library),
            [Runtime, Io, Formatter, Lists, Maps, Text, Unicode]);
        yield return RuntimeModuleSelection.BeamWithRegistryImports(Formatter, image(Formatter),
            [Binary, Runtime, Library, Lists, Text, Unicode]);
        yield return RuntimeModuleSelection.Beam(Module, image(Module), [.. Dependencies, Library]);
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image, ZipContractPart? part = null)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var exports = Cons.Items(input.Items[0]).Cast<TupleTerm>().Select(pair =>
            (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var selection = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        var selected = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(exports.Count == Exports && exports.SetEquals(selected.Exports.Where(item => item.Name != ModuleInfo)
            .Select(item => (item.Name, item.Arity))));
        Require(selected.RegistryImports.Count == 0);
        Require(vm.LibrarySelection.Modules.Where(item => image == null || !Images.ContainsKey(item.Module)).All(item =>
            item.Backend == RuntimeModuleBackend.Managed && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        if (image == null)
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
        var groups = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        var scenarios = Cons.Items(input.Items[3]).Cast<TupleTerm>().ToArray();
        ZipContractPart.Validate(scenarios);
        var chosen = part == null ? scenarios : scenarios.Where(part.Includes).ToArray();
        foreach (TupleTerm scenario in chosen)
        {
            var name = ((Atom)scenario.Items[0]).Name;
            var rows = new List<Term>();
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var contract = new ZipContract(caller, (BitString)input.Items[1], input.Items[2]);
                foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                {
                    Term key = row.Items[0];
                    Term actual = await contract.Observe(() => contract.Probe(name, key));
                    ++count;
                    if (!actual.Equals(row.Items[1]))
                        failures.Add($"{count} {name} expected {row.Items[1]}, got {actual}");
                    rows.Add(Term.Tuple(key, actual));
                }
            }
            );
            groups.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
        }
        if (failures.Count > 0)
            throw new InvalidDataException($"{Failure} {failures.Count}/{count}{System.Environment.NewLine}"
                + string.Join(System.Environment.NewLine, failures));
        byte[] result = ExternalTermFormat.Encode(Term.Tuple(
            input.Items[0],
            input.Items[1],
            input.Items[2],
            Cons.From(groups)
        ));
        var expected = part == null ? fixture : ExternalTermFormat.Encode(Term.Tuple(
            input.Items[0],
            input.Items[1],
            input.Items[2],
            Cons.From(chosen)
        ));
        Require(count == (part?.Observations ?? Count) && groups.Count == (part?.Names.Length ?? Groups));
        Require(result.AsSpan().SequenceEqual(expected));
        if (image == null) vm.AssertManagedOnly();

        return result;
    }

    private ValueTask<Term> Call(string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Module,
            function,
            args
        );

    private ValueTask<Term> Bif(string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Runtime,
            function,
            args
        );

    private ValueTask<Term> Apply(Term term, params Term[] args)
        => ((FunctionTerm)term).Invoke(context, args);

    private async ValueTask<Term> Shape(Term value)
    {
        if (value is not FunctionTerm) return value;
        var items = new List<Term>();
        foreach (var key in FunKeys)
            items.Add(await Bif(FunInfo, value, Term.A(key)));
        var pair = (TupleTerm)await Bif(FunInfo, value, Term.A(ZipContractNames.Environment));
        items.Add(Term.Tuple(Term.A(Captured), Term.I(Cons.Items(pair.Items[1]).Count())));

        return Cons.From(items);
    }

    private async ValueTask<Term> Observe(Func<ValueTask<Term>> action)
    {
        try
        {
            var result = await action();
            if (result is TupleTerm
                {
                    Items: [Atom { Name: Error }, TupleTerm
                    {
                        Items: [Atom { Name: ExitTag },
                TupleTerm { Items: [var reason, Cons trace] }]
                    }]
                })
            {
                if (reason is TupleTerm { Items: [Atom { Name: BadRecord }, TupleTerm record] })
                {
                    var fields = new List<Term>();
                    foreach (var field in record.Items)
                        fields.Add(await Shape(field));
                    reason = Term.Tuple(Term.A(BadRecord), Term.Tuple(fields.ToArray()));
                }

                return Term.Tuple(Term.A(Caught), reason, trace.Head);
            }

            return Term.Tuple(Term.A(Accepted), result);
        }
        catch (ErlangException failure)
        {
            return Term.Tuple(Term.A(Raised), Term.A(failure.ExceptionClass), failure.Reason);
        }
    }
}
