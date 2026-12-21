namespace Erlang.Tests;

internal static class ExportGlobalChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(ExportGlobalNames.Failure);
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ExportGlobalNames.Debug,
            function,
            arguments
        );

    internal static async Task Run()
    {
        var failures = new List<Exception>();
        foreach (bool privateProfile in new[] { false, true })
            try
            {
                await Profile(privateProfile);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        if (failures.Count != 0) throw new AggregateException(ExportGlobalNames.Failure, failures);
    }

    private static async Task Profile(bool privateProfile)
    {
        await using var runtime = privateProfile ? OwnedGuestRuntimeFactory.Create() : new ProcessRuntime();
        await DebugSharingAccess.PrepareSourceRuntime(runtime);
        await using var other = new ProcessRuntime();
        await other.InitializeModulesAsync(_ => { });
        var identity = new ExternalFunctionIdentity(Term.A(ExportGlobalNames.Runtime), Term.A(ExportGlobalNames.Function), 0);
        FunctionTerm global = runtime.Functions.External(runtime, identity);
        FunctionTerm separate = other.Functions.External(other, identity);
        Require(runtime.Functions.IsExternalEntry(global) && !runtime.Functions.IsExternalEntry(separate)
            && other.Functions.IsExternalEntry(separate) && !ReferenceEquals(global, separate));
        Require(!ExportGlobalAccess.HasModuleMarker(runtime, global));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        // Before any BEAM literal has referenced this function: actual permanent
        // export allocation already determines global storage provenance.
        await actor.InvokeAsync(async context =>
        {
            Require((await Call(context, ExportGlobalNames.Flat, global)).Equals(Term.I(2)));
            Require((await Call(context, ExportGlobalNames.Shared, global)).Equals(Term.I(0)));

            return Nil.Value;
        });
        FunctionTerm dynamic = (FunctionTerm)await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ExportGlobalNames.Runtime,
            ExportGlobalNames.MakeFun,
            identity.Module,
            identity.Function,
            Term.I(identity.Arity)
        ));
        FunctionTerm decoded = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(global)).Term;
        Require(ReferenceEquals(global, dynamic) && ReferenceEquals(global, decoded));

        byte[] image = BeamLiteralExportHostBytes.Image(ExternalTermFormat.Encode(Term.Tuple(global, global)));
        PreparedBeamImage prepared = runtime.Modules.PrepareBeam(image);
        Require(runtime.Modules.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
        TupleTerm literal = (TupleTerm)await actor.InvokeAsync(async context => await runtime.Modules.Call(context, BeamOpcodeEdgeNames.Module, BeamOpcodeEdgeNames.Run));
        Require(ReferenceEquals(global, literal.Items[0]) && ReferenceEquals(global, literal.Items[1])
            && runtime.Functions.IsExternalEntry((FunctionTerm)literal.Items[0]));
        Require(!ExportGlobalAccess.HasModuleMarker(runtime, global));
        // Public result is a detached DTO. The exact native literal/copy word
        // identity is checked inside a real guest before this Host boundary.
        Require(!ExportGlobalAccess.HasModuleMarker(runtime, literal));
        DebugGuestIdentityChecks.Portable(literal);
        await DebugGuestIdentityChecks.Prepare(runtime);
        await DebugGuestIdentityChecks.ExportCase(runtime, actor);
        await actor.InvokeAsync(async context =>
        {
            FunctionTerm keep = (FunctionTerm)await Call(
                context,
                ExportGlobalNames.Copy,
                global,
                Term.A(ExportGlobalNames.False)
            );
            FunctionTerm copy = (FunctionTerm)await Call(
                context,
                ExportGlobalNames.Copy,
                global,
                Term.A(ExportGlobalNames.True)
            );
            FunctionTerm copyFalse = (FunctionTerm)await Call(
                context,
                ExportGlobalNames.Copy,
                copy,
                Term.A(ExportGlobalNames.False)
            );
            FunctionTerm copyTrue = (FunctionTerm)await Call(
                context,
                ExportGlobalNames.Copy,
                copy,
                Term.A(ExportGlobalNames.True)
            );
            Require(ReferenceEquals(keep, global) && !ReferenceEquals(copy, global)
                && !ReferenceEquals(copy, copyFalse) && !ReferenceEquals(copy, copyTrue));
            foreach (var fresh in new[] { copy, copyFalse, copyTrue })
            {
                Require(!runtime.Functions.IsExternalEntry(fresh) && fresh.Equals(global)
                    && !DebugSharingAccess.Same(context, global, fresh));
                Require((await Call(context, ExportGlobalNames.Flat, fresh)).Equals(Term.I(2))
                    && (await Call(context, ExportGlobalNames.Shared, fresh)).Equals(Term.I(2)));
                Require((await fresh.Invoke(context, [])).Equals(context.Self));
            }
            // EXPORT_EXT decoding deliberately returns the canonical export slot;
            // it does not mutate the provenance of the original fresh wrapper.
            FunctionTerm imported = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(copy)).Term;
            Require(ReferenceEquals(imported, global) && !runtime.Functions.IsExternalEntry(copy));
            Require((await Call(context, ExportGlobalNames.Shared, global)).Equals(Term.I(0))
                && (await Call(context, ExportGlobalNames.Shared, copy)).Equals(Term.I(2)));
            await DebugGuestIdentityChecks.ExportNested395(context);

            return Nil.Value;
        });
    }

}
