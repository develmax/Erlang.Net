using Erlang;
namespace Erlang.Tests;

internal static class InternalPortLoaderHostChecks
{
    internal static async Task StatusAndOwner()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        var call = InternalPortLoaderHostAccess.Body(runtime, InternalPortLoaderHostNames.Call, 3);
        var control = InternalPortLoaderHostAccess.Body(runtime, InternalPortLoaderHostNames.Control, 3);
        var prepare = InternalPortLoaderHostAccess.Body(runtime, InternalPortLoaderHostNames.Prepare, 2);
        await actor.InvokeAsync(async context =>
        {
            foreach (var body in new[] { call, control })
                InternalPortLoaderHostAccess.Require((await body(
                    context,
                    new Term[] { Term.A(InternalPortLoaderHostNames.Missing), Term.I(0), Term.A(InternalPortLoaderHostNames.Data) }
                )).Equals(Term.A(InternalPortLoaderHostNames.BadArgument)));
            bool bad = false;
            try
            {
                await prepare(context, new Term[] { Term.I(17), new BitString(Array.Empty<byte>()) });
            }
            catch (ErlangException error)
            {
                bad = error.Reason.Equals(Term.A(InternalPortLoaderHostNames.BadArgument));
                Term? frame = Cons.Items(error.StackTraceTerm).FirstOrDefault();
                InternalPortLoaderHostAccess.Require(frame is TupleTerm { Items: [Atom { Name: InternalPortLoaderHostNames.Module }, Atom { Name: InternalPortLoaderHostNames.Prepare }, _, _] });
            }
            InternalPortLoaderHostAccess.Require(bad);

            return true;
        });
        await other.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                await call(context, new Term[] { Term.A(InternalPortLoaderHostNames.Missing), Term.I(0), Nil.Value });
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            InternalPortLoaderHostAccess.Require(refused);

            return true;
        });
    }

    internal static async Task PreparedImage()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var body = InternalPortLoaderHostAccess.Body(runtime, InternalPortLoaderHostNames.Prepare, 2);
        await actor.InvokeAsync(async context =>
        {
            Term name = Term.A(InternalPortLoaderHostNames.Leaf);
            Term expected = Term.Tuple(Term.A(InternalPortLoaderHostNames.Error), Term.A(InternalPortLoaderHostNames.BadFile));
            InternalPortLoaderHostAccess.Require((await body(
                context,
                new Term[] { name, new BitString(InternalPortLoaderHostAccess.Resource(InternalPortLoaderHostNames.LeafGzip)) }
            )).Equals(expected));
            Term prepared = await body(
                context,
                new Term[] { name, new BitString(InternalPortLoaderHostAccess.Resource(InternalPortLoaderHostNames.LeafBeam)) }
            );
            InternalPortLoaderHostAccess.Require(prepared is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.PreparedBeam });
            using var lease = runtime.ReferenceResources.AcquirePrepared((ReferenceTerm)prepared);
            InternalPortLoaderHostAccess.Require(lease is not null);
            PreparedBeamImage image = lease!.Value;
            InternalPortLoaderHostAccess.Require((await runtime.Modules.Call(
                context,
                InternalPortLoaderHostNames.Erlang,
                InternalPortLoaderHostNames.HasOnLoad,
                prepared
            )).Equals(Term.A(InternalPortLoaderHostNames.False)));
            InternalPortLoaderHostAccess.Require((await runtime.Modules.Call(
                context,
                InternalPortLoaderHostNames.Erlang,
                InternalPortLoaderHostNames.Finish,
                Term.List(prepared)
            )).Equals(Term.A(InternalPortLoaderHostNames.Ok)));
            InternalPortLoaderHostAccess.Require(ReferenceEquals(runtime.Modules.SourceOwner(InternalPortLoaderHostNames.Leaf, InternalPortLoaderHostNames.Answer, 0), image));
            InternalPortLoaderHostAccess.Require((await runtime.Modules.Call(context, InternalPortLoaderHostNames.Leaf, InternalPortLoaderHostNames.Answer)).Equals(Term.I(42)));

            return true;
        });
    }
}
