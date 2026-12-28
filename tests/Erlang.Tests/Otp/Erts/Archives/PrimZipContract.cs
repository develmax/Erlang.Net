using System.Security.Cryptography;
using static Erlang.Tests.PrimZipContractNames;

namespace Erlang.Tests;

internal sealed partial class PrimZipContract(ProcessContext context, BitString sample)
{
    internal static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new InvalidDataException($"{Failure} at line {line}");
    }

    private static IEnumerable<RuntimeModuleSelection> Selection(byte[]? image)
    {
        foreach (var item in LocalFileContract.Selection(null)) yield return item;
        yield return RuntimeModuleSelection.Managed(Zlib, [Runtime]);
        yield return image is null
            ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, image, Dependencies);
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var exports = Cons.Items(input.Items[0]).Cast<TupleTerm>().Select(pair =>
            (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var original = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null, StartLocalFileServer = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(original, options, default);
        var selected = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(exports.Count == Exports && exports.SetEquals(selected.Exports.Where(item => item.Name != ModuleInfo)
            .Select(item => (item.Name, item.Arity))));
        Require(selected.RegistryImports.Count == 0);
        Require(vm.LibrarySelection.Modules.Where(item => image == null || item.Module != Module).All(item =>
            item.Backend == RuntimeModuleBackend.Managed && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(selected.ManagedAssemblies.Count > 0);
        }
        else Require(selected.Backend == RuntimeModuleBackend.Beam && selected.InputSha256 == ImageHash);
        var groups = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        foreach (TupleTerm scenario in Cons.Items(input.Items[2]))
        {
            var name = ((Atom)scenario.Items[0]).Name;
            var rows = new List<Term>();
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var contract = new PrimZipContract(caller, (BitString)input.Items[1]);
                foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                {
                    Term key = row.Items[0];
                    Term actual = await Observe(() => contract.Probe(name, key));
                    ++count;
                    if (!actual.Equals(row.Items[1]))
                    {
                        var label = name is Disk or Memory ? ((TupleTerm)key).Items[0] : key;
                        failures.Add($"{count} {name} {label} expected {row.Items[1]}, got {actual}");
                    }
                    rows.Add(Term.Tuple(key, actual));
                }
            }
            );
            groups.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
        }
        if (failures.Count > 0)
            throw new InvalidDataException($"{Failure} {failures.Count}/{count}{System.Environment.NewLine}"
                + string.Join(System.Environment.NewLine, failures));
        byte[] result = ExternalTermFormat.Encode(Term.Tuple(input.Items[0], input.Items[1], Cons.From(groups)));
        Require(count == Count && groups.Count == Groups && result.AsSpan().SequenceEqual(fixture));
        if (image == null) vm.AssertManagedOnly();

        return result;
    }

    private ValueTask<Term> Call(string function, params Term[] args) => context.Runtime.Modules.Call(
        context,
        Module,
        function,
        args
    );

    private ValueTask<Term> Bif(string function, params Term[] args) => context.Runtime.Modules.Call(
        context,
        Runtime,
        function,
        args
    );

    private static Term Bool(bool value) => Term.A(value ? True : False);

    private static async ValueTask<Term> Observe(Func<ValueTask<Term>> invoke)
    {
        try
        {
            return Term.Tuple(Term.A(Returned), await invoke());
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(Raised), Term.A(error.ExceptionClass), error.Reason);
        }
    }

    private static Term SizedSource(BitString bytes) => Term.Tuple(Term.String(Name), bytes);

    private async ValueTask<Term> Probe(string group, Term key)
    {
        switch (group)
        {
            case Direct:
                var args = ((TupleTerm)key).Items;

                return await Call(((Atom)args[0]).Name, Cons.Items(args[1]).ToArray());
            case Split:
                return await Call(Splitter, ((TupleTerm)key).Items.ToArray());
            case Memory:
            case Disk:
                var data = (BitString)((TupleTerm)key).Items[1];

                return await RunInput(group, data, async path => await Finish(await Call(Open, path)));
            case Actor:
                return await RunInput(((Atom)key).Name, sample, Transfer);
            case OpenFilter:
                return await Finish(await Call(
                    Open,
                    Filter(((Atom)key).Name),
                    Nil.Value,
                    SizedSource(sample)
                ));
        }
        var opened = (TupleTerm)await Call(Open, SizedSource(sample));
        var archive = (TupleTerm)opened.Items[1];
        try
        {
            return group switch
            {
                FoldFilter => await Summary(await Call(
                    Fold,
                    Filter(((Atom)key).Name),
                    Nil.Value,
                    archive
                )),
                Input => await Apply(archive.Items[3], ((TupleTerm)key).Items.ToArray()),
                RoundTrip => await RoundTripFun(archive, ((Atom)key).Name),
                _ => throw new InvalidDataException(group)
            };
        }
        finally
        {
            Require(await Call(Close, archive) is Atom { Name: Ok });
        }
    }
}
