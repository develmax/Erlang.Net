using static Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal static partial class FilelibContract
{
    internal static IEnumerable<RuntimeModuleSelection> Selection(byte[]? image)
    {
        foreach (var selection in OsContract.Selection(null))
            yield return selection;
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(Ordsets, [Runtime, ListsApi]);
        yield return RuntimeModuleSelection.Managed(Sets, [Runtime, ListsApi, Maps]);
        yield return RuntimeModuleSelection.Managed(GbSets, [Runtime, ListsApi, Ordsets]);
        yield return RuntimeModuleSelection.Managed(Loader, LoaderDependencies);
        yield return RuntimeModuleSelection.Managed(Re, RegexDependencies);
        yield return image is null
            ? RuntimeModuleSelection.Managed(Module, Dependencies)
            : RuntimeModuleSelection.Beam(Module, image, Dependencies);
    }

    internal static void Require(
        bool condition,
        [System.Runtime.CompilerServices.CallerMemberName] string member = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        if (!condition)
            throw new InvalidDataException($"{Failure} {member} at line {line}");
    }

    internal static async Task Run(byte[]? image, Func<ProcessContext, Task> body, bool create = false)
    {
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image is null,
            StartDirectoryServer = true,
            AllowDirectoryCreation = create
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        var entry = vm.LibrarySelection.Modules.Single(module => module.Module == Module);
        Require(entry.RegistryImports.Count == 0);
        if (image is null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(module => module.Backend == RuntimeModuleBackend.Managed
                && module.RegistryImports.Count == 0 && module.InputSha256 is null));
            Require(entry.ManagedAssemblies.Count > 0);
        }
        else
            Require(entry.Backend == RuntimeModuleBackend.Beam && entry.InputSha256 == ImageHash);

        await OsContract.Exercise(vm, body);
        if (image is null)
            vm.AssertManagedOnly();
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? image)
    {
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(pair => (((Atom)pair.Items[0]).Name, (int)((Integer)pair.Items[1]).Value)).ToHashSet();
        var scenarios = new List<Term>();
        int successes = 0, errors = 0;
        await Run(
            image,
            async context =>
        {
            var vm = context.Runtime;
            Require(LocalApplicationHost.Attach(vm) is not null);
            var exports = vm.LibrarySelection.Modules.Single(module => module.Module == Module).Exports;
            Require(signatures.Count == SignatureCount && signatures.SetEquals(exports.Where(entry => entry.Name != Metadata)
                .Select(entry => (entry.Name, entry.Arity))));
            foreach (TupleTerm scenario in Cons.Items(data.Items[1]))
            {
                string category = ((Atom)scenario.Items[0]).Name;
                if (!OperatingSystem.IsWindows() && category == Windows)
                    continue;
                var rows = new List<Term>();
                foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                {
                    var function = ((Atom)row.Items[0]).Name;
                    var args = Cons.Items(row.Items[1]).ToArray();
                    Term observed;
                    try
                    {
                        var result = category == Matches ? await MatchCase(context, args)
                            : await vm.Modules.Call(
                                context,
                                category == Regex ? Re : Module,
                                function,
                                args
                            );
                        observed = Term.Tuple(Term.A(Ok), result);
                        successes++;
                    }
                    catch (ErlangException error)
                    {
                        observed = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                        errors++;
                    }
                    if (!observed.Equals(row.Items[2]))
                        throw new InvalidDataException($"{Failure} {category} {successes + errors} {function}/{args.Length}");
                    rows.Add(Term.Tuple(row.Items[0], row.Items[1], observed));
                }
                scenarios.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
            }
        }
        );
        var output = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(scenarios)));
        if (OperatingSystem.IsWindows())
        {
            Require(successes == Results && errors == Exceptions);
            Require(output.AsSpan().SequenceEqual(fixture));
        }
        else
            Require(successes + errors == PortableCount);

        return output;
    }

    private static async ValueTask<Term> MatchCase(ProcessContext context, Term[] args)
    {
        var registry = context.Runtime.Modules;
        var result = await registry.Call(
            context,
            Re,
            Compile,
            args[0],
            Term.List(Term.A(Unicode))
        );
        if (result is not TupleTerm
            {
                Items: [Atom { Name: Ok }, TupleTerm
                { Items: [Atom { Name: PatternTag }, var count, var unicode, var crlf, ReferenceTerm] } pattern]
            })
            throw new InvalidDataException(Failure);
        var match = await registry.Call(
            context,
            Re,
            RunRegex,
            args[1],
            pattern,
            Term.List(Term.Tuple(Term.A(Capture), Term.A(None)))
        );

        return Term.Tuple(
            count,
            unicode,
            crlf,
            match
        );
    }
}
