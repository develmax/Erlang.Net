using Erlang;
namespace Erlang.Tests;

internal static class EtsCursorEndChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsCompiled419.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsCursor420.Register(runtime, runtime.Modules);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async ValueTask<Term> Call(string function, params Term[] arguments) => await runtime.Modules.Call(
                context,
                EtsCursorEndNames.Ets,
                function,
                arguments
            );
            Term table = await Call(EtsCursorEndNames.New, Term.A(EtsCursorEndNames.Name), Term.List(Term.A(EtsCursorEndNames.Ordered)));
            var rows = Enumerable.Range(1, 1002).Select(i => Term.Tuple(Term.Tuple(Term.A(EtsCursorEndNames.B), Term.I(i)), Term.I(i))).ToArray();
            _ = await Call(EtsCursorEndNames.Insert, table, Term.List(rows));
            Term program = await Call(
                EtsCursorEndNames.Compile,
                Term.List(Term.Tuple(Term.A(EtsCursorEndNames.Wildcard), Nil.Value, Term.List(Term.A(EtsCursorEndNames.Whole))))
            );
            Term raw = Term.Tuple(
                table,
                Term.Tuple(Term.A(EtsCursorEndNames.A), Term.I(0)),
                Term.Tuple(Term.A(EtsCursorEndNames.A), Term.A(EtsCursorEndNames.Wildcard)),
                Term.I(2000),
                program,
                Nil.Value,
                Term.I(0),
                Term.I(0)
            );
            Term result = await Call(EtsCursorEndNames.Select, raw);
            if (result is not TupleTerm { Items.Count: 2 } pair || !pair.Items[0].Equals(Term.List(rows.Take(1000).ToArray())) || !pair.Items[1].Equals(Term.A(EtsCursorEndNames.End))) throw new InvalidOperationException(EtsCursorEndNames.Failure);

            return true;
        });
    }
}
