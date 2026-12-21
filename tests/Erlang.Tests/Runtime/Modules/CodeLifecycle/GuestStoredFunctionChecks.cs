using System.Runtime.CompilerServices;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class GuestStoredFunctionChecks
{
    internal static async Task SourceAndExternal()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        new Parser(GuestStoredFunctionNames.Source).ParseModule().Register(runtime.Modules);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(storage, context));
        await actor.InvokeAsync(async context =>
        {
            var shared = Term.Tuple(Term.I(407));
            Term environment = Term.Tuple(shared, shared);
            foreach (string functionName in new[] { GuestStoredFunctionNames.Make, GuestStoredFunctionNames.Named, GuestStoredFunctionNames.External })
            {
                Term[] arguments = functionName == GuestStoredFunctionNames.Make ? [environment] : [];
                var function = (FunctionTerm)await runtime.Modules.Call(
                    context,
                    GuestStoredFunctionNames.ModuleName,
                    functionName,
                    arguments
                );
                if (functionName == GuestStoredFunctionNames.Make)
                    function = BeamStoredFunctionAccess.RebindEnvironment521(runtime, function, environment);
                FunctionTerm copy = GuestStoredFunctionAccess.Copy(
                    storage,
                    context,
                    table,
                    function
                );
                GuestStoredFunctionAccess.Equal(function, copy, context.Self);
                if (functionName == GuestStoredFunctionNames.External)
                {
                    GuestStoredFunctionAccess.Require(runtime.Functions.IsExternalEntry(copy)
                        && (await copy.Invoke(context, [Cons.From([Term.I(1), Term.I(2)])])).Equals(Term.I(2)));
                    GuestStoredFunctionAccess.Refused(
                        storage,
                        context,
                        table,
                        new FunctionTerm(copy.ExternalIdentity!, (_, _) => ValueTask.FromResult<Term>(Nil.Value))
                    );
                }
                else
                {
                    Term value = await copy.Invoke(context, [Term.A(GuestStoredFunctionNames.Marker)]);
                    Term expected = functionName == GuestStoredFunctionNames.Make
                        ? Term.Tuple(environment, Term.A(GuestStoredFunctionNames.Marker))
                        : Term.Tuple(Term.A(GuestStoredFunctionNames.Hidden), Term.A(GuestStoredFunctionNames.Marker));
                    GuestStoredFunctionAccess.Require(value.Equals(expected));
                    if (functionName == GuestStoredFunctionNames.Make)
                    {
                        var copiedEnvironment = (TupleTerm)copy.Environment.Single();
                        GuestStoredFunctionAccess.Require(!ReferenceEquals(environment, copiedEnvironment)
                            && ReferenceEquals(copiedEnvironment.Items[0], copiedEnvironment.Items[1]));
                    }
                    GuestStoredFunctionAccess.Refused(
                        storage,
                        context,
                        table,
                        new FunctionTerm(
                            copy.LocalIdentity!,
                            copy.Arity,
                            copy.Environment,
                            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
                        )
                    );
                }
                FunctionTerm restored = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(function, new EtfEncodingOptions { FunctionOwner = context.Self })).Term;
                FunctionTerm restoredCopy = GuestStoredFunctionAccess.Copy(
                    storage,
                    context,
                    table,
                    restored
                );
                GuestStoredFunctionAccess.Equal(restored, restoredCopy, context.Self);
                Term argument = functionName == GuestStoredFunctionNames.External ? Cons.From([Term.I(1)]) : Term.A(GuestStoredFunctionNames.Marker);
                GuestStoredFunctionAccess.Require((await restored.Invoke(context, [argument])).Equals(await restoredCopy.Invoke(context, [argument])));
            }
            FunctionTerm interpreted = (FunctionTerm)await Execution.EvaluateAsync(new Parser(GuestStoredFunctionNames.Interpreted).ParseExpression(), context);
            FunctionTerm interpretedCopy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                interpreted
            );
            GuestStoredFunctionAccess.Require((await interpretedCopy.Invoke(context, [Term.I(407)])).Equals(
                Term.Tuple(Term.A(GuestStoredFunctionNames.InterpretedAtom), Term.I(407))));
            FunctionTerm foreignExternal = foreign.Functions.External(foreign, new ExternalFunctionIdentity(
                Term.A(ErlangModuleNames.Module), Term.A(GuestStoredFunctionNames.Length), 1));
            GuestStoredFunctionAccess.Refused(
                storage,
                context,
                table,
                foreignExternal
            );

            return true;
        });
        var detached = await actor.InvokeAsync(context => StoreResource(context, storage, table));
        GuestStoredFunctionAccess.Collected(detached.Function);
        GuestStoredFunctionAccess.Collected(detached.Environment);
        await actor.InvokeAsync(async context =>
        {
            FunctionTerm copy = BeamStoredFunctionAccess.Read(
                storage,
                context,
                table,
                detached.Slot
            );
            var returned = (TupleTerm)await copy.Invoke(context, [Nil.Value]);
            var env = (TupleTerm)returned.Items[0];
            using var resource = runtime.ReferenceResources.AcquireBinary((ReferenceTerm)env.Items[0]);
            GuestStoredFunctionAccess.Require(resource is not null
                && resource.Value.ToArray().SequenceEqual(GuestStoredFunctionNames.ResourceBytes));
            EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
        EtsFoundationAccess.Empty(storage);
        GuestStoredFunctionAccess.Collected(detached.Resource);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(long Slot, WeakReference<object> Function, WeakReference<object> Environment, WeakReference<object> Resource)> StoreResource(
        ProcessContext context, object storage, Term table
    )
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(GuestStoredFunctionNames.ResourceBytes);
        var environment = Term.Tuple(resource, new BitString(GuestStoredFunctionNames.ResourceBytes));
        FunctionTerm function = (FunctionTerm)await context.Runtime.Modules.Call(
            context,
            GuestStoredFunctionNames.ModuleName,
            GuestStoredFunctionNames.Make,
            environment
        );
        long slot = EtsFoundationAccess.Store(
            storage,
            context,
            table,
            Term.Tuple(function)
        );

        return (slot, new(function), new(environment), new(resource));
    }

    internal static async Task RestoredHasNoReadCallback()
    {
        await using var runtime = new ProcessRuntime(1);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(storage, context));
        int calls = 0;
        await actor.InvokeAsync(async context =>
        {
            var identity = new LocalFunctionIdentity(
                Term.A(GuestStoredFunctionNames.SdkModule),
                Term.A(GuestStoredFunctionNames.SdkName),
                0,
                0,
                new BitString(new byte[FunctionCodeLayout.UniqueBytes])
            );
            FunctionTerm restored = runtime.Functions.Restore(
                runtime,
                identity,
                0,
                [Term.Tuple(Term.I(407))]
            );
            runtime.Functions.Register(
                identity,
                0,
                1,
                _ =>
            {
                Interlocked.Increment(ref calls);

                return new FunctionTerm(0, (_, _) => ValueTask.FromResult<Term>(Term.A(GuestStoredFunctionNames.SdkResult)));
            }
            );
            FunctionTerm copy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                restored
            );
            GuestStoredFunctionAccess.Require(calls == 0);
            GuestStoredFunctionAccess.Equal(restored, copy, context.Self);
            GuestStoredFunctionAccess.Require((await copy.Invoke(context, [])).Equals(Term.A(GuestStoredFunctionNames.SdkResult)) && calls == 1);
            FunctionTerm opaque = runtime.Functions.Restore(
                runtime,
                identity,
                0,
                [Nil.Value]
            );
            GuestStoredFunctionAccess.Require(calls == 2);
            GuestStoredFunctionAccess.Refused(
                storage,
                context,
                table,
                opaque
            );
            GuestStoredFunctionAccess.Require(calls == 2);
            EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
    }

    internal static async Task OriginalBeamRestored()
    {
        await StubBeforeLoad();
        await using var runtime = new ProcessRuntime(1);
        PreparedBeamImage prepared = BeamStoredFunctionAccess.Publish(runtime);
        ModuleCodeImage image = runtime.Modules.CurrentCodeImage(prepared.Name)!;
        object storage = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(storage, context));
        FunctionTerm restored = await actor.InvokeAsync(async context =>
        {
            FunctionTerm function = (FunctionTerm)await runtime.Modules.Call(
                context,
                prepared.Name,
                BeamClosureHostNames.Make,
                Term.I(BeamClosureHostNames.Capture)
            );
            var options = new EtfEncodingOptions { FunctionOwner = context.Self };
            var forgedLegacy = new FunctionTerm(
                function.LocalIdentity! with { OldUnique = 1, LegacyIndex = int.MaxValue },
                function.Arity,
                function.Environment,
                (_, _) => ValueTask.FromResult<Term>(Nil.Value)
            );
            FunctionTerm canonical = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(forgedLegacy, options)).Term;
            GuestStoredFunctionAccess.Equal(function, canonical, context.Self);
            GuestStoredFunctionAccess.Require((await canonical.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
            FunctionTerm decoded = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(function, options)).Term;
            FunctionTerm copy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                decoded
            );
            GuestStoredFunctionAccess.Equal(decoded, copy, context.Self);
            GuestStoredFunctionAccess.Require((await copy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
            foreach (FunctionTerm invalid in new[] {
                runtime.Functions.Restore(
                    runtime,
                    function.LocalIdentity!,
                    function.Arity + 1,
                    function.Environment
                ),
                runtime.Functions.Restore(
                    runtime,
                    function.LocalIdentity!,
                    function.Arity,
                    []
                ),
                runtime.Functions.Restore(
                    runtime,
                    function.LocalIdentity! with { Index = int.MaxValue },
                    function.Arity,
                    function.Environment
                )
            })
            {
                FunctionTerm invalidCopy = GuestStoredFunctionAccess.Copy(
                    storage,
                    context,
                    table,
                    invalid
                );
                bool badfun = false;
                try
                {
                    _ = await invalidCopy.Invoke(context, Enumerable.Repeat<Term>(Nil.Value, invalidCopy.Arity).ToArray());
                }
                catch (ErlangException failure)
                {
                    badfun = failure.Reason is TupleTerm { Items.Count: 2 } pair && pair.Items[0].Equals(Term.A(ErlangErrorReasons.BadFunction));
                }
                GuestStoredFunctionAccess.Require(badfun);
            }

            return copy;
        });
        GuestStoredFunctionAccess.Require(runtime.Modules.DeleteModule(prepared.Name).Equals(Term.A(ErlangBooleanAtoms.True)));
        object session = NifAdmissionHostBridge.Call(runtime.Modules, BeamStoredFunctionNames.PreparePurge, prepared.Name)!;
        try
        {
            Task<Term> pending = await actor.Invoke(context => restored.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]).AsTask());
            GuestStoredFunctionAccess.Require(!pending.IsCompleted && BeamStoredFunctionAccess.Active(await actor.Ready, image) == 0);
            NifAdmissionHostBridge.Call(
                runtime.Modules,
                BeamStoredFunctionNames.FinishPurge,
                session,
                false
            );
            GuestStoredFunctionAccess.Require((await pending.WaitAsync(BeamClosurePurgeHostNames.Deadline)).Equals(Term.I(BeamClosureHostNames.Result)));
        }
        finally
        {
            if (runtime.Modules.PendingPurge(image) is not null)
                NifAdmissionHostBridge.Call(
                    runtime.Modules,
                    BeamStoredFunctionNames.FinishPurge,
                    session,
                    false
                );
        }
        object completed = NifAdmissionHostBridge.Call(runtime.Modules, BeamStoredFunctionNames.PreparePurge, prepared.Name)!;
        NifAdmissionHostBridge.Call(
            runtime.Modules,
            BeamStoredFunctionNames.FinishPurge,
            completed,
            true
        );
        GuestStoredFunctionAccess.Require(!runtime.Modules.HasOldCode(prepared.Name));
        BeamStoredFunctionAccess.Publish(runtime);
        await actor.InvokeAsync(async context =>
        {
            GuestStoredFunctionAccess.Require((await restored.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
            EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
    }

    private static async Task StubBeforeLoad()
    {
        await using var runtime = new ProcessRuntime(1);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            GuestStoredFunctionAccess.Require(!runtime.Modules.IsModuleLoaded(BeamClosureHostNames.Module));
            Term table = EtsFoundationAccess.Create(storage, context);
            var identity = new LocalFunctionIdentity(
                Term.A(BeamClosureHostNames.Module),
                null,
                0,
                1,
                new BitString(Convert.FromHexString(BeamClosureHostNames.Checksum)),
                byte.MaxValue
            );
            var wireOnly = new FunctionTerm(
                identity,
                1,
                [Term.I(BeamClosureHostNames.Capture)],
                (_, _) => ValueTask.FromResult<Term>(Nil.Value)
            );
            var options = new EtfEncodingOptions { FunctionOwner = context.Self };
            FunctionTerm stub = (FunctionTerm)runtime.ImportExternalTerm(ExternalTermFormat.Encode(wireOnly, options)).Term;
            FunctionTerm stubCopy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                stub
            );
            BeamStoredFunctionAccess.Publish(runtime);
            FunctionTerm direct = (FunctionTerm)await runtime.Modules.Call(
                context,
                BeamClosureHostNames.Module,
                BeamClosureHostNames.Make,
                Term.I(BeamClosureHostNames.Capture)
            );
            GuestStoredFunctionAccess.Require(direct.LocalIdentity!.OldUnique == 1 && direct.LocalIdentity.OldIndex == byte.MaxValue);
            FunctionTerm directCopy = GuestStoredFunctionAccess.Copy(
                storage,
                context,
                table,
                direct
            );
            GuestStoredFunctionAccess.Equal(direct, stubCopy, context.Self);
            GuestStoredFunctionAccess.Equal(direct, directCopy, context.Self);
            GuestStoredFunctionAccess.Require((await stubCopy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result))
                && (await directCopy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)])).Equals(Term.I(BeamClosureHostNames.Result)));
            EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
    }
}
