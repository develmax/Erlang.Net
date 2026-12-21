namespace Erlang.Tests;

internal static class FunEntryPublicationChecks
{
    internal static async Task History()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        int before = FunEntryPublicationAccess.FunctionEntries(runtime);
        PreparedBeamImage image = runtime.Modules.PrepareBeam(BeamStoredFunctionAccess.Bytes());
        FunEntryPublicationAccess.Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        FunEntryPublicationAccess.Require(FunEntryPublicationAccess.FunctionEntries(runtime) == before);
        FunEntryPublicationAccess.Purge(runtime, image.Name);
        FunEntryPublicationAccess.Require(FunEntryPublicationAccess.FunctionEntries(runtime) == before);
        FunEntryPublicationAccess.PrimitiveArchive(runtime);
        await actor.InvokeAsync(async context =>
        {
            FunctionTerm restored = FunEntryPublicationAccess.ImportForged(context);
            FunEntryPublicationAccess.Metadata(restored, true);
            object storage = EtsFoundationAccess.Get(runtime);
            Term table = EtsFoundationAccess.Create(storage, context);
            FunctionTerm copy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                restored
            );
            GuestStoredFunctionAccess.Equal(restored, copy, context.Self);
            BeamStoredFunctionAccess.Publish(runtime);
            FunctionTerm direct = (FunctionTerm)await runtime.Modules.Call(
                context,
                image.Name,
                BeamClosureHostNames.Make,
                Term.I(BeamClosureHostNames.Capture)
            );
            FunEntryPublicationAccess.Metadata(direct, true);
            GuestStoredFunctionAccess.Equal(direct, copy, context.Self);
            FunEntryPublicationAccess.Require((await copy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
            EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
    }

    internal static async Task Preflight()
    {
        foreach (bool duplicate in new[] { false, true })
        {
            await using var runtime = new ProcessRuntime(1);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            PreparedBeamImage first = runtime.Modules.PrepareBeam(BeamStoredFunctionAccess.Bytes());
            if (duplicate)
            {
                PreparedBeamImage second = runtime.Modules.PrepareBeam(BeamStoredFunctionAccess.Bytes());
                FunEntryPublicationAccess.Require(runtime.Modules.PublishPreparedBeam(first, second).Status == BeamPublicationStatus.Duplicated);
            }
            FunEntryPublicationAccess.Require(!runtime.Modules.IsModuleLoaded(first.Name));
            await actor.InvokeAsync(async context =>
            {
                FunctionTerm restored = FunEntryPublicationAccess.ImportForged(context);
                FunEntryPublicationAccess.Metadata(restored, false);
                FunEntryPublicationAccess.Require(runtime.Modules.PublishPreparedBeam(first).Status == BeamPublicationStatus.Published);
                FunctionTerm direct = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    first.Name,
                    BeamClosureHostNames.Make,
                    Term.I(BeamClosureHostNames.Capture)
                );
                FunEntryPublicationAccess.Metadata(direct, false);
                GuestStoredFunctionAccess.Equal(restored, direct, context.Self);

                return true;
            });
        }
    }

    internal static async Task LockOrder()
    {
        await using var runtime = new ProcessRuntime(1);
        var invalidExternal = new ExternalFunctionIdentity(Term.A(ErlangModuleNames.Module), Term.A(FunEntryPublicationNames.Length), 0);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task lookups = Task.Run(async () =>
        {
            await start.Task;
            for (int index = 0; index < FunEntryPublicationNames.ExternalAttempts; index++)
            {
                bool rejected = false;
                try
                {
                    _ = runtime.Functions.External(runtime, invalidExternal, true);
                }
                catch (ErlangException failure)
                {
                    rejected = failure.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
                FunEntryPublicationAccess.Require(rejected);
            }
        });
        Task publication = Task.Run(async () =>
        {
            await start.Task;
            for (int index = 0; index < FunEntryPublicationNames.Iterations; index++)
            {
                PreparedBeamImage image = runtime.Modules.PrepareBeam(BeamStoredFunctionAccess.Bytes());
                FunEntryPublicationAccess.Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                FunEntryPublicationAccess.Purge(runtime, image.Name);
            }
        });
        start.SetResult();
        await Task.WhenAll(lookups, publication).WaitAsync(BeamClosurePurgeHostNames.Deadline);
        FunEntryPublicationAccess.PrimitiveArchive(runtime);
    }
}
