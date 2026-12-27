using static Erlang.GbTreeNames;
using static Erlang.GbSetsNames;
using static Erlang.Tests.ManagedGbSetsTestNames;

namespace Erlang.Tests;

internal static class ManagedGbSetsChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Shape, Structure);
        test(Callbacks, Traversal);
        test(Concurrent, Branches);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module)]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static async Task Structure()
    {
        await using var original = new ProcessRuntime();
        Require(!original.Modules.IsModuleLoaded(Module));
        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Single();
        Require(selected.Module == Module && selected.Backend == RuntimeModuleBackend.Managed
            && selected.ManagedAssemblies.Count > 0 && selected.Exports.Count == Exports);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string name, params Term[] args)
                => await runtime.Modules.Call(
                    context,
                    Module,
                    name,
                    args
                );

            Term one = new FloatTerm(1.0);
            Term list = Term.List(
                one,
                Term.I(2),
                Term.I(3),
                Term.I(4)
            );
            Term tree = await Call(FromList, Term.List(
                one,
                Term.I(1),
                Term.I(4),
                Term.I(2),
                Term.I(3)
            ));
            Term nil = Term.A(Leaf);
            Term first = Term.Tuple(one, nil, nil);
            Term last = Term.Tuple(Term.I(4), nil, nil);
            Term left = Term.Tuple(Term.I(2), first, nil);
            Require(tree.Equals(Term.Tuple(Term.I(4), Term.Tuple(Term.I(3), left, last))));
            Require((await Call(ToList, tree)).Equals(list));
            Require((await Call(AddElement, Term.I(1), tree)).Equals(tree));
            Require((await Call(IsMember, Term.I(1), tree)).Equals(Term.A(ErlangBooleanAtoms.True)));

            // The union merge constructs the tree from a reversed list.
            Term merged = await Call(Union, await Call(Empty), tree);
            Term right = Term.Tuple(Term.I(3), nil, last);
            Require(merged.Equals(Term.Tuple(Term.I(4), Term.Tuple(Term.I(2), first, right))));
            Require((await Call(IsEqual, tree, merged)).Equals(Term.A(ErlangBooleanAtoms.True)));
            Term a = await Call(FromOrdset, Term.List(Term.I(1), Term.I(3)));
            Term b = await Call(FromOrdset, Term.List(Term.I(0), one));
            Require((await Call(Intersection, a, b)).Equals(await Call(Singleton, one)));
            Require((await Call(Subtract, a, b)).Equals(await Call(Singleton, Term.I(3))));

            Term iterator = await Call(
                IteratorFrom,
                Term.I(2),
                merged,
                Term.A(Reversed)
            );
            foreach (Term expected in new Term[] { Term.I(2), one })
            {
                var next = (TupleTerm)await Call(Next, iterator);
                Require(next.Items[0].Equals(expected));
                iterator = next.Items[1];
            }
            Require((await Call(Next, iterator)).Equals(Term.A(NoResult)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Traversal()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string name, params Term[] args)
                => await runtime.Modules.Call(
                    context,
                    Module,
                    name,
                    args
                );

            Term tree = await Call(FromOrdset, Term.List(
                Term.I(1),
                Term.I(2),
                Term.I(3),
                Term.I(4)
            ));
            var seen = new List<Term>();
            var map = new FunctionTerm(1, (_, args) =>
            {
                seen.Add(args[0]);

                return ValueTask.FromResult(args[0]);
            });
            Require((await Call(Map, map, tree)).Equals(tree));
            Require(seen.SequenceEqual([Term.I(3), Term.I(4), Term.I(2), Term.I(1)]));
            seen.Clear();
            var fold = new FunctionTerm(2, (_, args) =>
            {
                seen.Add(args[0]);

                return ValueTask.FromResult<Term>(new Cons(args[0], args[1]));
            });
            var reversed = await Call(
                Fold,
                fold,
                Nil.Value,
                tree
            );
            Require(reversed.Equals(Term.List(
                Term.I(4),
                Term.I(3),
                Term.I(2),
                Term.I(1)
            )));
            Require(seen.SequenceEqual([Term.I(1), Term.I(2), Term.I(3), Term.I(4)]));
            try
            {
                await Call(FilterMap, map, tree);

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), Term.I(3))));
                Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[0].Equals(Term.A(Module)));
            }
            var fail = new FunctionTerm(
                1,
                (_, args) =>
                args[0].Equals(Term.I(3))
                    ? throw new ErlangException(Term.I(3), ErlangExceptionClasses.Throw)
                    : ValueTask.FromResult<Term>(Term.A(ErlangBooleanAtoms.True))
            );
            try
            {
                await Call(Filter, fail, tree);

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.ExceptionClass == ErlangExceptionClasses.Throw && error.Reason.Equals(Term.I(3)));
                Require(Cons.Items(error.StackTraceTerm).OfType<TupleTerm>()
                    .Count(frame => frame.Items[0].Equals(Term.A(Module))) == FilterFrames);
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Branches()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term keys = Cons.From(Enumerable.Range(1, 64).Select(i => Term.I(i)));
        Term original = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            FromOrdset,
            keys
        ));
        var results = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async key =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                var branch = await runtime.Modules.Call(
                    context,
                    Module,
                    Delete,
                    Term.I(key),
                    original
                );

                return await runtime.Modules.Call(
                    context,
                    Module,
                    Difference,
                    original,
                    branch
                );
            });
        }));
        Require(results.SequenceEqual(Enumerable.Range(1, Workers).Select(key =>
            Term.Tuple(Term.I(1), Term.Tuple(Term.I(key), Term.A(Leaf), Term.A(Leaf))))));
        Term unchanged = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            ToList,
            original
        ));
        Require(unchanged.Equals(keys));
        runtime.AssertManagedOnly();
    }
}
