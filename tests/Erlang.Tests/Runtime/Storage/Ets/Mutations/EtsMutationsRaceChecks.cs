using Erlang;
namespace Erlang.Tests;

internal static class EtsMutationsRaceChecks
{
    internal static async Task SingleWinners()
    {
        await using var runtime = new ProcessRuntime();
        EtsMutationsChecks.Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsMutationsNames.Ets,
            EtsMutationsNames.New,
            Term.A(EtsMutationsNames.Table),
            Term.List(Term.A(EtsMutationsNames.Public))
        ));
        var actors = Enumerable.Range(0, EtsMutationsNames.Actors).Select(_ => new RuntimeNodeFoundationHostActor(runtime)).ToArray();
        try
        {
            Term[] inserted = await Task.WhenAll(actors.Select((actor, index) => actor.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.InsertNew,
                table,
                Term.Tuple(Term.I(1), Term.I(index))
            ))));
            EtsMutationsChecks.Require(inserted.Count(x => x.Equals(Term.A(ErlangBooleanAtoms.True))) == 1);
            Term[] taken = await Task.WhenAll(actors.Select(actor => actor.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Take,
                table,
                Term.I(1)
            ))));
            EtsMutationsChecks.Require(taken.Count(x => x is Cons) == 1 && taken.Count(x => x is Nil) == actors.Length - 1);
        }
        finally
        {
            foreach (var actor in actors) await actor.DisposeAsync();
            _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Delete,
                table
            ));
        }
    }

    internal static async Task Updates()
    {
        await using var runtime = new ProcessRuntime();
        EtsMutationsChecks.Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var left = new RuntimeNodeFoundationHostActor(runtime);
        await using var right = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsMutationsNames.Ets,
            EtsMutationsNames.New,
            Term.A(EtsMutationsNames.Table),
            Term.List(Term.A(EtsMutationsNames.Public))
        ));
        _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsMutationsNames.Ets,
            EtsMutationsNames.Insert,
            table,
            Term.Tuple(Term.I(1), Term.I(0), Term.I(0))
        ));

        async Task Write(RuntimeNodeFoundationHostActor actor, int position)
        {
            for (int index = 1; index <= EtsMutationsNames.Iterations; index++)
                _ = await actor.InvokeAsync(async c => await runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.Update,
                    table,
                    Term.I(1),
                    Term.Tuple(Term.I(position), Term.I(index))
                ));
        }
        try
        {
            await Task.WhenAll(Write(left, 2), Write(right, 3));
            Term value = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Lookup,
                table,
                Term.I(1)
            ));
            EtsMutationsChecks.Require(value.Equals(Term.List(Term.Tuple(Term.I(1), Term.I(EtsMutationsNames.Iterations), Term.I(EtsMutationsNames.Iterations)))));
        }
        finally
        {
            _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Delete,
                table
            ));
        }
    }
}
