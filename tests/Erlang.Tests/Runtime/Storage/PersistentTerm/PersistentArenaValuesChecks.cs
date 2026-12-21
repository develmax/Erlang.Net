using System.Numerics;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class PersistentArenaValuesChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        new Parser(GuestStoredFunctionNames.Source).ParseModule().Register(runtime.Modules);
        PreparedBeamImage beam = BeamStoredFunctionAccess.Publish(runtime);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            await actor.InvokeAsync(async context =>
            {
                var shared = Term.Tuple(Term.A(PersistentArenaHostNames.Shared), Term.List(Term.I(41), Term.I(6)));
                var resource = runtime.ReferenceResources.CreateBinary(PersistentArenaHostNames.ResourceBytes);
                var buffer = new BitString(Enumerable.Range(0, 2048).Select(index => (byte)index).ToArray());
                BitString sub = buffer.SliceBits(5, 1001);
                var environment = Term.Tuple(shared, resource, sub);
                var ast = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    GuestStoredFunctionNames.ModuleName,
                    GuestStoredFunctionNames.Make,
                    environment
                );
                // Public module entry imports/exports a detached environment.
                // Build the persistent input alias from the actual returned FUN;
                // equal Host input bytes alone do not establish object sharing.
                var actualEnvironment = (TupleTerm)ast.Environment.Single();
                var actualSub = (BitString)actualEnvironment.Items[2];
                PersistentArenaHostAccess.Require(actualEnvironment.Equals(environment) && actualSub.Equals(sub));
                var external = (FunctionTerm)await runtime.Modules.Call(context, GuestStoredFunctionNames.ModuleName,
                    GuestStoredFunctionNames.External);
                var original = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    beam.Name,
                    BeamClosureHostNames.Make,
                    Term.I(BeamClosureHostNames.Capture)
                );
                var restored = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(original,
                    new EtfEncodingOptions { FunctionOwner = context.Self })).Term;
                var record = new NativeRecordTerm(
                    Term.A(PersistentArenaHostNames.RecordModule),
                    Term.A(PersistentArenaHostNames.RecordName),
                    true,
                    [new KeyValuePair<Atom, Term>(Term.A(PersistentArenaHostNames.Field), shared)]
                );
                var map = new MapTerm([new KeyValuePair<Term, Term>(Term.I(1), shared),
                    new KeyValuePair<Term, Term>(new FloatTerm(1), Term.I(2))]);
                var aliases = Term.Tuple(
                    shared,
                    shared,
                    new TupleTerm(shared.Items),
                    new TupleTerm(shared.Items)
                );
                var primitives = Term.Tuple(
                    Nil.Value,
                    Term.A(PersistentArenaHostNames.Atom),
                    new Integer(BigInteger.One << 4096),
                    new FloatTerm(-0.0),
                    new Cons(Term.I(1), Term.I(2)),
                    map,
                    record,
                    context.Self,
                    new Pid(PersistentArenaHostNames.ExternalNode, 17, 3),
                    new PortTerm(PersistentArenaHostNames.ExternalNode, 19, 3),
                    new ReferenceTerm(PersistentArenaHostNames.ExternalNode, new uint[] { 1, 3, 7 }, 3),
                    resource,
                    new BitString(PersistentArenaHostNames.ResourceBytes),
                    actualSub
                );
                var functions = Term.Tuple(
                    ast,
                    external,
                    original,
                    restored
                );
                var key = Term.Tuple(shared, Term.A(PersistentArenaHostNames.Key));
                var value = Term.Tuple(aliases, primitives, functions);
                PersistentArenaHostAccess.Require(ReferenceEquals(
                    ((TupleTerm)((FunctionTerm)functions.Items[0]).Environment.Single()).Items[2],
                    primitives.Items[^1]
                ));
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    value
                );
                var copy = (TupleTerm)PersistentArenaHostAccess.Get(store, context, key);
                PersistentArenaHostAccess.Require(copy.Equals(value) && !ReferenceEquals(copy, value));
                var copyAlias = (TupleTerm)copy.Items[0];
                PersistentArenaHostAccess.Require(ReferenceEquals(copyAlias.Items[0], copyAlias.Items[1])
                    && !ReferenceEquals(copyAlias.Items[0], shared)
                    && !ReferenceEquals(copyAlias.Items[2], copyAlias.Items[3]));
                var pair = (TupleTerm)Cons.Items(PersistentArenaHostAccess.GetAll(store, context)).Single();
                var copiedKey = (TupleTerm)pair.Items[0];
                var copiedValue = (TupleTerm)pair.Items[1];
                PersistentArenaHostAccess.Require(ReferenceEquals(copiedKey.Items[0], ((TupleTerm)copiedValue.Items[0]).Items[0]));
                var copyPrimitives = (TupleTerm)copy.Items[1];
                var copiedSub = (BitString)copyPrimitives.Items[^1];
                PersistentArenaHostAccess.Require(copiedSub.Equals(sub)
                    && PersistentArenaHostAccess.Number(copiedSub, PersistentArenaHostNames.BinaryReferenced)
                        == PersistentArenaHostAccess.Number(sub, PersistentArenaHostNames.BinaryReferenced));
                var copyFunctions = (TupleTerm)copy.Items[2];
                var copiedEnvironment = (TupleTerm)((FunctionTerm)copyFunctions.Items[0]).Environment.Single();
                PersistentArenaHostAccess.Require(ReferenceEquals(copiedEnvironment.Items[2], copiedSub));
                for (int index = 0; index < functions.Items.Count; index++)
                    GuestStoredFunctionAccess.Equal((FunctionTerm)functions.Items[index], (FunctionTerm)copyFunctions.Items[index], context.Self);
                PersistentArenaHostAccess.Require((await ((FunctionTerm)copyFunctions.Items[0]).Invoke(context, [Nil.Value])).Equals(Term.Tuple(environment, Nil.Value))
                    && (await ((FunctionTerm)copyFunctions.Items[1]).Invoke(context, [Term.List(Term.I(1), Term.I(2))])).Equals(Term.I(2))
                    && (await ((FunctionTerm)copyFunctions.Items[2]).Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
                object before = PersistentArenaHostAccess.Info(store, context);
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    value,
                    true
                );
                PersistentArenaHostAccess.Require(before.Equals(PersistentArenaHostAccess.Info(store, context)));
                Term deep = Nil.Value;
                for (int index = 0; index < PersistentArenaHostNames.Deep; index++) deep = new Cons(Term.I(index), deep);
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    Term.A(PersistentArenaHostNames.OtherKey),
                    deep
                );
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Get(store, context, Term.A(PersistentArenaHostNames.OtherKey)).Equals(deep));

                return true;
            });
        }
        finally
        {
            await PersistentArenaHostAccess.Close(store);
        }
        PersistentArenaHostAccess.Empty(store);
    }
}
