namespace Erlang.Tests;

internal static class EtsCompiledOwnerChecks
{
    internal static async Task Run()
    {
        var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            await EtsCompiledAccess.Initialize(runtime);
            await EtsCompiledAccess.Initialize(foreign);
            actor = new(runtime);
            await using var other = new RuntimeNodeFoundationHostActor(foreign);
            Term program = await actor.InvokeAsync(async context => await EtsCompiledAccess.Call(context,
                EtsCompiledTestNames.Compile, EtsCompiledAccess.IdentitySpec));
            ErlangFunction ownerBody = EtsCompiledAccess.Body(runtime, EtsCompiledTestNames.IsCompiled, 1);
            ErlangFunction otherBody = EtsCompiledAccess.Body(foreign, EtsCompiledTestNames.IsCompiled, 1);
            await other.InvokeAsync(async context =>
            {
                EtsCompiledAccess.Require((await otherBody(context, [program])).Equals(Term.A(EtsCompiledTestNames.False)));
                bool refused = false;
                try
                {
                    _ = await ownerBody(context, [program]);
                }
                catch (ArgumentException)
                {
                    refused = true;
                }
                EtsCompiledAccess.Require(refused);

                return true;
            });
            ProcessContext saved = await actor.Ready;
            await actor.InvokeAsync(async context =>
            {
                int before = runtime.ReferenceResources.LiveResources;
                ((CancellationTokenSource)typeof(ProcessContext).GetProperty(PersistentArenaHostNames.Stop,
                    PersistentArenaHostNames.Members)!.GetValue(context)!).Cancel();
                bool refused = false;
                try
                {
                    _ = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, EtsCompiledAccess.IdentitySpec);
                }
                catch (OperationCanceledException)
                {
                    refused = true;
                }
                EtsCompiledAccess.Require(refused && runtime.ReferenceResources.LiveResources == before);

                return true;
            });
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                _ = await ownerBody(saved, [program]);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            EtsCompiledAccess.Require(closed && runtime.ReferenceResources.LiveResources == 0);
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            finally
            {
                await runtime.DisposeAsync();
            }
        }
    }
}
