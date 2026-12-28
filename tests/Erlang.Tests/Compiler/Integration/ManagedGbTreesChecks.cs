using static Erlang.GbTreeNames;
using static Erlang.GbTreesNames;
using static Erlang.Tests.ManagedGbTreesTestNames;

namespace Erlang.Tests;

internal static class ManagedGbTreesChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Shape, Structure);
        test(Cursor, Iteration);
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
            Term pairs = Term.List(
                Term.Tuple(Term.I(1), Term.I(10)),
                Term.Tuple(one, Term.I(11)),
                Term.Tuple(Term.I(3), Term.I(30)),
                Term.Tuple(Term.I(2), Term.I(20)),
                Term.Tuple(Term.I(4), Term.I(40))
            );
            Term tree = await Call(FromList, pairs);
            Term nil = Term.A(Leaf);
            Term left = Term.Tuple(
                Term.I(2),
                Term.I(20),
                Term.Tuple(
                    one,
                    Term.I(11),
                    nil,
                    nil
                ),
                nil
            );
            Term right = Term.Tuple(
                Term.I(4),
                Term.I(40),
                nil,
                nil
            );
            Require(tree.Equals(Term.Tuple(Term.I(4), Term.Tuple(
                Term.I(3),
                Term.I(30),
                left,
                right
            ))));
            Require((await Call(Get, Term.I(1), tree)).Equals(Term.I(11)));
            Term changed = await Call(
                Update,
                Term.I(1),
                Term.I(12),
                tree
            );
            Require((await Call(Keys, changed)).Equals(Term.List(
                Term.I(1),
                Term.I(2),
                Term.I(3),
                Term.I(4)
            )));
            var seen = new List<Term>();
            var callback = new FunctionTerm(2, (_, args) =>
            {
                seen.Add(args[0]);

                return ValueTask.FromResult(args[1]);
            });
            Require((await Call(Map, callback, tree)).Equals(tree));
            Require(seen.SequenceEqual([Term.I(3), Term.I(2), one, Term.I(4)]));
            try
            {
                await Call(
                    Insert,
                    Term.I(1),
                    Term.I(100),
                    tree
                );

                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(Term.Tuple(Term.A(KeyExists), Term.I(1))));
                Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[0].Equals(Term.A(Module)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Iteration()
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

            Term tree = await Call(Empty);
            for (int key = 1; key <= 128; key++)
                tree = await Call(
                    Insert,
                    Term.I(key),
                    Term.I(-key),
                    tree
                );
            Term iterator = await Call(
                IteratorFrom,
                Term.I(64),
                tree,
                Term.A(Reversed)
            );
            Term smaller = await Call(Delete, Term.I(64), tree);
            Require((await Call(TakeAny, Term.I(64), smaller)).Equals(Term.A(Missing)));
            Require((await Call(Take, Term.I(64), tree)).Equals(Term.Tuple(Term.I(-64), smaller)));
            for (int key = 64; key > 0; key--)
            {
                var next = (TupleTerm)await Call(Next, iterator);
                Require(next.Items[0].Equals(Term.I(key)) && next.Items[1].Equals(Term.I(-key)));
                iterator = next.Items[2];
            }
            Require((await Call(Next, iterator)).Equals(Term.A(NoResult)));
            Require((await Call(ToList, smaller)).Equals(await Call(ToList, await Call(Balance, smaller))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Branches()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        var pairs = Cons.From(Enumerable.Range(1, 64).Select(i => Term.Tuple(Term.I(i), Term.I(-i))));
        Term original = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            FromOrddict,
            pairs
        ));
        var results = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async key =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
            {
                var branch = await runtime.Modules.Call(
                    context,
                    Module,
                    Enter,
                    Term.I(key),
                    Term.I(key),
                    original
                );

                return await runtime.Modules.Call(
                    context,
                    Module,
                    Get,
                    Term.I(key),
                    branch
                );
            });
        }));
        Require(results.SequenceEqual(Enumerable.Range(1, Workers).Select(key => Term.I(key))));
        Term unchanged = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            ToList,
            original
        ));
        Require(unchanged.Equals(pairs));
        runtime.AssertManagedOnly();
    }
}
