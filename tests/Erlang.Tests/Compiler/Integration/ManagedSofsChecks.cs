using static Erlang.SofsNames;
using static Erlang.Tests.ManagedSofsTestNames;

namespace Erlang.Tests;

internal static class ManagedSofsChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Owners);
        test(Types, Representations);
        test(Callbacks, Mapping);
        test(Ownership, Graphs);
        test(Concurrent, SharedInputs);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Module,[DigraphLibraryNames.Graph]),
            RuntimeModuleSelection.Managed(DigraphLibraryNames.Graph,DigraphLibraryNames.GraphDependencies),
            RuntimeModuleSelection.Managed(ErlangModuleNames.Module),
            RuntimeModuleSelection.Managed(RuntimeEtsFacetNames.Module),
            RuntimeModuleSelection.Managed(ListModuleNames.Module),
            RuntimeModuleSelection.Managed(QueueModuleNames.Module)
        ]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static ValueTask<Term> Call(ProcessContext context, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            Module,
            name,
            args
        );

    private static async Task Owners()
    {
        await using var original = new ProcessRuntime();
        Require(!original.Modules.IsModuleLoaded(Module));
        try
        {
            RuntimeModuleSelection.Managed(Module);

            throw new InvalidOperationException(Failure);
        }
        catch (ArgumentException error)
        {
            Require(error.Message.Contains(LibrarySelectionNames.Dependency, StringComparison.Ordinal));
        }
        await using var runtime = await Create();
        var target = runtime.LibrarySelection.Modules.Single(row => row.Module == Module);
        Require(target.ManagedAssemblies.Count > 0 && target.Exports.Count == Exports);
        Require(runtime.LibrarySelection.Modules.All(row => row.Backend == RuntimeModuleBackend.Managed));
        foreach (var export in target.Exports)
        {
            Require(runtime.Modules.HasExport(Module, export.Name, export.Arity));
            Require(runtime.Modules.SourceOwner(Module, export.Name, export.Arity) is not PreparedBeamImage);
        }

        runtime.AssertManagedOnly();
    }

    private static async Task Representations()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term one = Term.I(1);
            Term two = Term.I(2);
            Term floating = new FloatTerm(1.0);
            Term items = Term.List(one, two, floating);
            var plain = await Call(context, Set, items);
            var inferred = await Call(context, FromTerm, items);
            Require((await Call(context, ToExternal, plain)).Equals(Term.List(one, two)));
            Require((await Call(context, ToExternal, inferred)).Equals(Term.List(floating, two)));
            Require((await Call(
                context,
                IsEqual,
                plain,
                inferred
            )).Equals(Term.A(ErlangBooleanAtoms.True)));

            Term nested = await Call(context, FromTerm, Term.List(Nil.Value, Term.List(one)));
            Require((await Call(context, TypeOf, nested)).Equals(Term.List(Term.List(Term.A(AtomType)))));
            var elements = await Call(context, ToSets, nested);
            Require((await Call(context, FromSets, elements)).Equals(nested));

            Term rows = Term.List(Term.Tuple(one, two), Term.Tuple(two, one));
            Term relation = await Call(context, Relation, rows);
            Term identity = await Call(
                context,
                RelativeProduct,
                relation,
                relation
            );
            Require((await Call(context, ToExternal, identity)).Equals(Term.List(Term.Tuple(one, one), Term.Tuple(two, two))));
            Term keyed = await Call(
                context,
                Set,
                items,
                Term.List(Term.A(KeyType))
            );
            try
            {
                await Call(
                    context,
                    Union,
                    plain,
                    keyed
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(TypeMismatch)));
                Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[1].Equals(Term.A(Union)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Mapping()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term one = Term.I(1);
            Term two = Term.I(2);
            Term first = Term.Tuple(one, two);
            Term second = Term.Tuple(two, one);
            Term relation = await Call(context, Relation, Term.List(first, second));
            var events = new List<Term>();
            var callback = new FunctionTerm(1, (_, args) =>
            {
                events.Add(args[0]);

                return ValueTask.FromResult(((TupleTerm)args[0]).Items[1]);
            });
            Term answer = await Call(
                context,
                Projection,
                Term.Tuple(Term.A(External), callback),
                relation
            );
            Require((await Call(context, ToExternal, answer)).Equals(Term.List(one, two)));
            Require(events.SequenceEqual([Term.Tuple(Term.A(AtomType), Term.A(AtomType)), first, first, second]));

            int count = 0;
            var failure = new FunctionTerm(
                1,
                (_, args) =>
            {
                if (++count > 1)
                    throw new ErlangException(Term.A(Event), ErlangExceptionClasses.Throw);

                return ValueTask.FromResult(args[0]);
            }
            );
            try
            {
                await Call(
                    context,
                    Projection,
                    failure,
                    relation
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(count == 2 && error.ExceptionClass == ErlangExceptionClasses.Throw && error.Reason.Equals(Term.A(Event)));
                Require(Cons.Items(error.StackTraceTerm).Cast<TupleTerm>().Any(frame => frame.Items[1].Equals(Term.A(Projection))));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Graphs()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> TableIds()
                => Cons.From(Cons.Items(await runtime.Modules.Call(context, RuntimeEtsFacetNames.Module, Tables)).OrderBy(static value => value));

            Term before = await TableIds();
            Term one = Term.I(1);
            Term two = Term.I(2);
            Term row = Term.Tuple(one, Term.List(two));
            Term input = await Call(context, Family, Term.List(row, Term.Tuple(two, Nil.Value)));
            Term options = Term.List(Term.A(AcyclicGraph));
            Term graph = await Call(
                context,
                FamilyToDigraph,
                input,
                options
            );
            try
            {
                Require((await Call(context, DigraphToFamily, graph)).Equals(input));
            }
            finally
            {
                await runtime.Modules.Call(
                    context,
                    DigraphLibraryNames.Graph,
                    DeleteGraph,
                    graph
                );
            }

            Term cyclic = await Call(context, Family, Term.List(row, Term.Tuple(two, Term.List(one))));
            try
            {
                await Call(
                    context,
                    FamilyToDigraph,
                    cyclic,
                    options
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.A(Cyclic)));
            }

            Require((await TableIds()).Equals(before));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task SharedInputs()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term source = Cons.From(Enumerable.Range(1, Workers).Select(i => Term.Tuple(Term.I(i), Term.I(-i))));
        Term relation = await owner.InvokeAsync(async context => await Call(context, Relation, source));
        var answers = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async i =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                Term family = await Call(context, RelationToFamily, relation);
                Term rows = await Call(context, FamilyToRelation, family);
                Term keys = await Call(context, Set, Term.List(Term.I(i)));
                Term values = await Call(
                    context,
                    Image,
                    rows,
                    keys
                );

                return await Call(context, ToExternal, values);
            });
        }));
        Require(answers.SequenceEqual(Enumerable.Range(1, Workers).Select(i => Term.List(Term.I(-i)))));
        Require((await owner.InvokeAsync(async context => await Call(context, ToExternal, relation))).Equals(source));
        runtime.AssertManagedOnly();
    }
}
