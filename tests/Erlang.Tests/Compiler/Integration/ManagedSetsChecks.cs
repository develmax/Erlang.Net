using static Erlang.SetsNames;
using static Erlang.Tests.ManagedSetsTestNames;

namespace Erlang.Tests;

internal static class ManagedSetsChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Structure, Linear);
        test(Mixed, Versions);
        test(Concurrent, Branches);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Term Old => Term.List(Term.Tuple(Term.A(SetsNames.Version), Term.I(LinearVersion)));

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module)]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true },
        CancellationToken.None
    );

    private static async Task Linear()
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

            Term values = Cons.From(Enumerable.Range(1, 80).Select(i => Term.I(i)));
            var initial = (TupleTerm)await Call(FromList, values, Old);
            var expanded = (TupleTerm)await Call(AddElement, Term.I(81), initial);
            Require(initial.Items[SlotsField].Equals(Term.I(16)) && initial.Items[SizeField].Equals(Term.I(80)));
            Require(expanded.Items[SlotsField].Equals(Term.I(17)) && expanded.Items[CapacityField].Equals(Term.I(32)));
            Require(((TupleTerm)expanded.Items[SegmentField]).Items.Count == 2);
            Term smaller = expanded;
            for (int key = 81; key >= 51; key--)
                smaller = await Call(DelElement, Term.I(key), smaller);
            Require(((TupleTerm)smaller).Items[SlotsField].Equals(Term.I(16)));
            Require(((TupleTerm)smaller).Items[CapacityField].Equals(Term.I(16)));
            Term colliding = Term.List(
                Term.I(1),
                Term.I(17),
                Term.I(33),
                Term.I(49)
            );
            Term table = await Call(FromList, colliding, Old);
            var events = new List<Term>();
            var keep = new FunctionTerm(1, (_, args) =>
            {
                events.Add(args[0]);

                return ValueTask.FromResult<Term>(Term.A(ErlangBooleanAtoms.True));
            });
            Term filtered = await Call(Filter, keep, table);
            Require((await Call(ToList, table)).Equals(colliding));
            Require((await Call(ToList, filtered)).Equals(Cons.From(Cons.Items(colliding).Reverse())));
            Require(events.SequenceEqual(Cons.Items(colliding).Reverse()));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Versions()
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

            Term values = Term.List(
                Term.I(1),
                new FloatTerm(1),
                new FloatTerm(-0.0),
                new FloatTerm(0.0)
            );
            Term table = await Call(FromList, values, Old);
            Term map = await Call(FromList, values);
            Require((await Call(Size, table)).Equals(Term.I(4)) && map is MapTerm { Entries.Count: 4 });
            Require((await Call(IsEqual, map, table)).Equals(Term.A(ErlangBooleanAtoms.True)));
            Require(await Call(Union, table, map) is TupleTerm && await Call(Intersection, table, map) is MapTerm);
            var invalid = new FunctionTerm(1, (_, _) => ValueTask.FromResult<Term>(Term.A(InvalidResult)));
            foreach (Term source in new[] { table, map })
            {
                try
                {
                    await Call(Filter, invalid, source);

                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    string reason = source is MapTerm ? ErlangErrorReasons.BadFilter : ErlangErrorReasons.CaseClause;
                    Require(error.Reason.Equals(Term.Tuple(Term.A(reason), Term.A(InvalidResult))));
                    Require(error.StackTraceTerm is Cons { Head: TupleTerm frame } && frame.Items[0].Equals(Term.A(Module)));
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Branches()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term original = await owner.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            Module,
            FromList,
            Cons.From(Enumerable.Range(1, 160).Select(i => Term.I(i))),
            Old
        ));
        var branches = await Task.WhenAll(Enumerable.Range(1, Workers).Select(async i =>
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);

            return await actor.InvokeAsync(async context =>
                await runtime.Modules.Call(
                    context,
                    Module,
                    AddElement,
                    Term.I(-i),
                    original
                ));
        }));
        Require(branches.Distinct().Count() == Workers);
        await owner.InvokeAsync(async context =>
        {
            Require((await runtime.Modules.Call(
                context,
                Module,
                Size,
                original
            )).Equals(Term.I(160)));
            for (int index = 0; index < branches.Length; index++)
            {
                Term key = Term.I(-index - 1);
                Require((await runtime.Modules.Call(
                    context,
                    Module,
                    IsElement,
                    key,
                    branches[index]
                )).Equals(Term.A(ErlangBooleanAtoms.True)));
                Require((await runtime.Modules.Call(
                    context,
                    Module,
                    IsElement,
                    key,
                    original
                )).Equals(Term.A(ErlangBooleanAtoms.False)));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
