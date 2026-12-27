using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using static Erlang.Tests.DigraphContractNames;

namespace Erlang.Tests;

internal static class DigraphContract
{
    internal static RuntimeLibrarySelection Selection(byte[]? graph, byte[]? utilities)
    {
        var choices = GraphDependencies.Append(Sets).Select(RuntimeModuleSelection.Managed).ToList();
        choices.Add(graph is null ? RuntimeModuleSelection.Managed(Graph, GraphDependencies)
            : RuntimeModuleSelection.Beam(Graph, graph, GraphDependencies));
        choices.Add(utilities is null ? RuntimeModuleSelection.Managed(Utilities, UtilityDependencies)
            : RuntimeModuleSelection.Beam(Utilities, utilities, UtilityDependencies));

        return new RuntimeLibrarySelection(choices);
    }

    internal static void Require(bool valid)
    {
        if (!valid)
            throw new InvalidDataException(Failure);
    }

    internal static async Task<byte[]> Replay(byte[] fixture, byte[]? graph, byte[]? utilities)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == InputDigest);
        bool strict = graph is null && utilities is null;
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            Selection(graph, utilities),
            new RuntimeLibraryStartupOptions { ManagedOnly = strict },
            CancellationToken.None);
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = new HashSet<(string Module, string Function, int Arity)>();
        foreach (TupleTerm image in Cons.Items(data.Items[0]))
        {
            string module = ((Atom)image.Items[0]).Name;
            var receipt = runtime.LibrarySelection.Modules.Single(row => row.Module == module);
            bool managed = module == Graph ? graph is null : utilities is null;
            Require((receipt.Backend == RuntimeModuleBackend.Managed) == managed
                && receipt.RegistryImports.Count == 0 && receipt.NativePrimitives.Count == 0);
            if (managed)
                Require(receipt.InputSha256 is null && receipt.ManagedAssemblies.Count != 0);
            else
                Require(receipt.InputSha256 == (module == Graph ? GraphDigest : UtilityDigest));

            var exported = Cons.Items(image.Items[1]).Cast<TupleTerm>()
                .Select(row => (((Atom)row.Items[0]).Name, (int)((Integer)row.Items[1]).Value)).ToHashSet();
            Require(exported.SetEquals(receipt.Exports.Where(e => e.Name != Metadata).Select(e => (e.Name, e.Arity))));
            foreach (var (function, arity) in exported)
                signatures.Add((module, function, arity));
        }
        Require(signatures.Count == Exports);
        if (strict)
        {
            Require(runtime.ManagedOnly && runtime.LibrarySelection.Modules.All(module =>
                module.Backend == RuntimeModuleBackend.Managed && module.InputSha256 is null && module.RegistryImports.Count == 0));
            runtime.AssertManagedOnly();
        }

        var scenarios = new List<Term>();
        var errors = new List<Term>();
        int operations = 0;
        Exception? failure = null;
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                foreach (TupleTerm scenario in Cons.Items(data.Items[1]))
                {
                    var graphs = new Dictionary<string, Term>(StringComparer.Ordinal);
                    var rows = new List<Term>();
                    foreach (TupleTerm row in Cons.Items(scenario.Items[1]))
                    {
                        string module = ((Atom)row.Items[0]).Name;
                        string function = ((Atom)row.Items[1]).Name;
                        Term[] args = Cons.Items(row.Items[2]).Select(value =>
                            value is Atom atom ? graphs.GetValueOrDefault(atom.Name, value) : value).ToArray();
                        signatures.Remove((module, function, args.Length));
                        Term actual = await runtime.Modules.Call(
                            context,
                            module,
                            function,
                            args
                        );
                        Term mode = row.Items[3];
                        Term result;
                        switch (mode)
                        {
                            case Atom { Name: Raw }:
                                result = actual;
                                break;
                            case Atom { Name: Sort }:
                                result = await runtime.Modules.Call(
                                    context,
                                    Lists,
                                    Sort,
                                    actual
                                );
                                break;
                            case Atom { Name: Info }:
                                result = await Information(context, (TupleTerm)args[0], actual);
                                break;
                            case TupleTerm { Items: [Atom { Name: Store }, Atom token] }:
                                result = await Describe(context, (TupleTerm)actual);
                                graphs[token.Name] = actual;
                                break;
                            default:
                                throw new InvalidDataException(Failure);
                        }
                        operations++;
                        if (!result.Equals(row.Items[4]))
                            throw new InvalidDataException($"{Failure} {scenario.Items[0]}/{operations} {row} {result}");
                        rows.Add(Term.Tuple(
                            row.Items[0],
                            row.Items[1],
                            row.Items[2],
                            mode,
                            result
                        ));
                    }
                    scenarios.Add(Term.Tuple(scenario.Items[0], Cons.From(rows)));
                }
                foreach (TupleTerm row in Cons.Items(data.Items[2]))
                {
                    string module = ((Atom)row.Items[0]).Name;
                    string function = ((Atom)row.Items[1]).Name;
                    Term[] args = Cons.Items(row.Items[2]).ToArray();
                    Term result;
                    try
                    {
                        result = await runtime.Modules.Call(
                            context,
                            module,
                            function,
                            args
                        );
                    }
                    catch (ErlangException error)
                    {
                        result = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                    }
                    if (!result.Equals(row.Items[3]))
                        throw new InvalidDataException($"{Failure} {row} {result}");
                    errors.Add(Term.Tuple(
                        row.Items[0],
                        row.Items[1],
                        row.Items[2],
                        result
                    ));
                }
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var exit = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(TimeLimit));
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
        Require(exit is Atom { Name: Normal } && operations == Operations && errors.Count == Exceptions && signatures.Count == 0);
        if (strict)
            runtime.AssertManagedOnly();

        byte[] output = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(scenarios), Cons.From(errors)));
        Require(output.AsSpan().SequenceEqual(fixture));

        return output;
    }

    private static ValueTask<Term> Table(ProcessContext context, Term table, string field)
        => context.Runtime.Modules.Call(
            context,
            Ets,
            Info,
            table,
            Term.A(field)
        );

    private static async ValueTask<Term> Describe(ProcessContext context, TupleTerm graph)
    {
        Require(graph.Items is [Atom { Name: Graph }, _, _, _, _]);
        Term[] tables = graph.Items.Skip(1).Take(3).ToArray();
        Require(tables.Distinct().Count() == 3 && tables.All(table => table is ReferenceTerm));
        var rows = new List<Term>();
        foreach (Term table in tables)
        {
            Require((await Table(context, table, Owner)).Equals(context.Self));
            rows.Add(Term.Tuple(
                await Table(context, table, TableName),
                await Table(context, table, TableType),
                await Table(context, table, Protection),
                await Table(context, table, Size)
            ));
        }

        return Term.Tuple(graph.Items[4], Cons.From(rows));
    }

    private static async ValueTask<Term> Information(ProcessContext context, TupleTerm graph, Term result)
    {
        var values = Cons.Items(result).Cast<TupleTerm>().ToArray();
        Require(values is [
        { Items: [Atom { Name: Cyclicity }, _] },
        { Items: [Atom { Name: Memory }, Integer] },
        { Items: [Atom { Name: Protection }, _] }
        ]);
        var words = ((Integer)values[1].Items[1]).Value;
        var sum = System.Numerics.BigInteger.Zero;
        foreach (Term table in graph.Items.Skip(1).Take(3))
            sum += ((Integer)await Table(context, table, Memory)).Value;
        Require(words > 0 && words == sum);

        return Term.Tuple(values[0].Items[1], values[2].Items[1], Term.A(MemoryVerified));
    }
}
