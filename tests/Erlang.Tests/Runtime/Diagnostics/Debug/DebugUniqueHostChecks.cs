using System.Numerics;

namespace Erlang.Tests;

internal static class DebugUniqueHostChecks
{
    private static void Require(bool value)
    {
        if (!value)
            throw new InvalidOperationException(DebugUniqueHostNames.Failure);
    }

    private static async Task Enable(RuntimeNodeFoundationHostActor actor)
    {
        await actor.InvokeAsync(async context =>
        {
            await context.Runtime.Modules.Call(
                context,
                DebugUniqueHostNames.Runtime,
                DebugUniqueHostNames.Flag,
                Term.A(DebugUniqueHostNames.Logger),
                Term.A(DebugUniqueHostNames.Undefined)
            );
            await DebugInternalAccess.Enabled(context, true);

            return true;
        });
    }

    private static ValueTask<Term> Next(ProcessContext context)
        => context.Runtime.Modules.Call(
            context,
            DebugUniqueHostNames.Runtime,
            DebugUniqueHostNames.Unique,
            Term.List(Term.A(DebugUniqueHostNames.Monotonic), Term.A(DebugUniqueHostNames.Positive))
        );

    internal static async Task Isolation()
    {
        await using var first = new ProcessRuntime();
        await using var second = new ProcessRuntime();
        await DebugInternalAccess.Initialize(first);
        await DebugInternalAccess.Initialize(second);
        await using var a = new RuntimeNodeFoundationHostActor(first);
        await using var b = new RuntimeNodeFoundationHostActor(second);
        await Enable(a);
        await Enable(b);
        await a.InvokeAsync(async context =>
        {
            await DebugInternalAccess.Set(context, Term.A(DebugUniqueHostNames.State), Term.I(100));
            Require((await Next(context)).Equals(Term.I(102)));

            return true;
        });
        await b.InvokeAsync(async context =>
        {
            Require((await Next(context)).Equals(Term.I(1)));
            await DebugInternalAccess.Set(context, Term.A(DebugUniqueHostNames.State), Term.I(10));
            Require((await Next(context)).Equals(Term.I(12)));

            return true;
        });
        await a.InvokeAsync(async context =>
        {
            Require((await DebugInternalAccess.Get(context, Term.A(DebugUniqueHostNames.State))).Equals(Term.I(101)));
            Require((await Next(context)).Equals(Term.I(103)));

            return true;
        });
    }

    internal static async Task Parallel()
    {
        await using var runtime = new ProcessRuntime();
        await DebugInternalAccess.Initialize(runtime);
        await using var control = new RuntimeNodeFoundationHostActor(runtime);
        await Enable(control);
        await control.InvokeAsync(async context =>
        {
            await DebugInternalAccess.Set(context, Term.A(DebugUniqueHostNames.State), Term.I(0));

            return true;
        });
        var actors = new List<RuntimeNodeFoundationHostActor>();
        try
        {
            for (int i = 0; i < DebugUniqueHostNames.Actors; i++)
                actors.Add(new(runtime));

            var groups = await Task.WhenAll(actors.Select(actor => actor.InvokeAsync(async context =>
            {
                var values = new List<BigInteger>();
                for (int i = 0; i < DebugUniqueHostNames.PerActor; i++)
                    values.Add(((Integer)await Next(context)).Value);

                return values;
            })));
            BigInteger[] values = groups.SelectMany(group => group).Order().ToArray();
            Require(values.Length == DebugUniqueHostNames.Actors * DebugUniqueHostNames.PerActor);
            for (int i = 0; i < values.Length; i++)
                Require(values[i] == i + 2);

            await control.InvokeAsync(async context =>
            {
                Require(((Integer)await DebugInternalAccess.Get(context, Term.A(DebugUniqueHostNames.State))).Value == values.Length);

                return true;
            });
        }
        finally
        {
            foreach (var actor in actors)
                await actor.DisposeAsync();
        }
    }
}
