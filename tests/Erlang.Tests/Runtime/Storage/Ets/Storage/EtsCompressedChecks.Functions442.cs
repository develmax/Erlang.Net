using Erlang;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    internal static async Task FunctionsAndCensus()
    {
        await using var runtime = new ProcessRuntime(1);
        Install(runtime);
        PreparedBeamImage prepared = BeamStoredFunctionAccess.Publish(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        foreach (bool compressed in new[] { false, true })
        {
            Term options = Term.List(
                Term.A(EtsCompressedTestNames.Kinds[0]),
                Term.Tuple(Term.A(EtsCompressedTestNames.KeyPosition), Term.I(EtsCompressedTestNames.KeyField))
            );
            if (compressed) options = new Cons(Term.A(EtsCompressedTestNames.Compressed), options);
            Term table = await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.New,
                Term.A(EtsCompressedTestNames.Name),
                options
            ));
            await actor.InvokeAsync(async context =>
            {
                var value = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    prepared.Name,
                    BeamClosureHostNames.Make,
                    Term.I(BeamClosureHostNames.Capture)
                );
                var key = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    prepared.Name,
                    BeamClosureHostNames.Make,
                    Term.I(BeamClosureHostNames.OtherCapture)
                );
                Require(value.Environment.Count != 0 && key.Environment.Count != 0);
                await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Insert,
                    table,
                    Term.Tuple(value, key)
                );
                var rows = (Cons)await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Lookup,
                    table,
                    key
                );
                var row = (TupleTerm)rows.Head;
                var valueCopy = (FunctionTerm)row.Items[EtsCompressedTestNames.ValueField - 1];
                var keyCopy = (FunctionTerm)row.Items[EtsCompressedTestNames.KeyField - 1];
                Require(!ReferenceEquals(value, valueCopy) && !ReferenceEquals(key, keyCopy));
                Require(value.Equals(valueCopy) && key.Equals(keyCopy));
                Require((await valueCopy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
                Require((await keyCopy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.OtherResult)));

                return Nil.Value;
            });
            await actor.Invoke(context =>
            {
                object payload = Field(Property(Slot(storage, table), EtsCompressedTestNames.PayloadProperty), EtsCompressedTestNames.PayloadField)!;
                object? encoded = Field(payload, EtsCompressedTestNames.CompressedField);
                Require((encoded is not null) == compressed);
                if (compressed) Require(Field(payload, EtsCompressedTestNames.NodesField) is null);

                return Census(
                    runtime,
                    storage,
                    table,
                    encoded,
                    expectedBeamRecipes: 2
                );
            });
            await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsCompressedTestNames.Delete,
                table
            ));
            EtsFoundationAccess.Empty(storage);
        }
    }
}
