using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class BeamStoredFunctionChecks
{
    internal static async Task GraphAndAuthenticity()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        PreparedBeamImage prepared = BeamStoredFunctionAccess.Publish(runtime);
        BeamStoredFunctionAccess.Publish(foreign);
        ModuleCodeImage image = runtime.Modules.CurrentCodeImage(prepared.Name)!;
        object store = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var foreignActor = new RuntimeNodeFoundationHostActor(foreign);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
        FunctionTerm foreignFunction = await foreignActor.InvokeAsync(async context => (FunctionTerm)await foreign.Modules.Call(
            context,
            prepared.Name,
            BeamClosureHostNames.Make,
            Term.I(BeamClosureHostNames.Capture)
        ));
        await actor.InvokeAsync(async context =>
        {
            FunctionTerm source = (FunctionTerm)await runtime.Modules.Call(
                context,
                prepared.Name,
                BeamClosureHostNames.Make,
                Term.I(BeamClosureHostNames.Capture)
            );
            long slot = EtsFoundationAccess.Store(
                store,
                context,
                table,
                Term.Tuple(source)
            );
            FunctionTerm copy = BeamStoredFunctionAccess.Read(
                store,
                context,
                table,
                slot
            );
            var encoding = new EtfEncodingOptions { FunctionOwner = context.Self };
            BeamStoredFunctionAccess.Require(!ReferenceEquals(source, copy) && source.Equals(copy)
                && source.GetHashCode() == copy.GetHashCode()
                && ExternalTermFormat.Encode(source, encoding).SequenceEqual(ExternalTermFormat.Encode(copy, encoding)));
            object binding = BeamStoredFunctionAccess.CallFactory(BeamStoredFunctionNames.CaptureBinding, runtime, copy);
            object execution = BeamStoredFunctionAccess.Property(binding, BeamStoredFunctionNames.Execution);
            object originalExecution = BeamStoredFunctionAccess.Property(prepared, BeamStoredFunctionNames.ExecutionIdentity);
            BeamStoredFunctionAccess.Require(ReferenceEquals(execution, originalExecution)
                && ReferenceEquals(BeamStoredFunctionAccess.Property(execution, BeamStoredFunctionNames.Owner), prepared)
                && ReferenceEquals(BeamStoredFunctionAccess.Property(execution, BeamStoredFunctionNames.Image), image)
                && ReferenceEquals(
                    BeamStoredFunctionAccess.Property(execution, BeamStoredFunctionNames.NativePrimitives),
                    BeamStoredFunctionAccess.Property(originalExecution, BeamStoredFunctionNames.NativePrimitives)
                ));
            _ = BeamStoredFunctionAccess.CallFactory(
                BeamStoredFunctionNames.RequireKnown,
                copy,
                BeamStoredFunctionAccess.Property(binding, BeamStoredFunctionNames.Code),
                BeamStoredFunctionAccess.Property(binding, BeamStoredFunctionNames.TableIndex)
            );
            Term result = await copy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
            BeamStoredFunctionAccess.Require(result.Equals(Term.I(BeamClosureHostNames.Result))
                && BeamStoredFunctionAccess.Active(context, image) == 0);
            FunctionTerm[] rejected = [
                new FunctionTerm(
                    source.LocalIdentity!,
                    source.Arity,
                    source.Environment,
                    (_, _) => ValueTask.FromResult<Term>(Nil.Value)
                ),
                new FunctionTerm(0, (_, _) => ValueTask.FromResult<Term>(Nil.Value)),
                foreignFunction
            ];
            foreach (FunctionTerm invalid in rejected)
            {
                var before = EtsFoundationAccess.Snapshot(store);
                bool refused = false;
                try
                {
                    EtsFoundationAccess.Store(
                        store,
                        context,
                        table,
                        Term.Tuple(context.Self, invalid)
                    );
                }
                catch (NotSupportedException failure) when (failure.Message == EtsFoundationNames.UnsupportedFunction)
                {
                    refused = true;
                }
                BeamStoredFunctionAccess.Require(refused && before.Equals(EtsFoundationAccess.Snapshot(store)));
            }

            return true;
        });
        var failedResource = await actor.InvokeAsync(context => RejectNestedFunction(
            context,
            store,
            table,
            prepared.Name
        ));
        BeamStoredFunctionAccess.RequireCollected(failedResource);
        var detached = await actor.InvokeAsync(context => StoreResourceClosure(
            context,
            store,
            table,
            prepared.Name
        ));
        BeamStoredFunctionAccess.RequireCollected(detached.Function);
        BeamStoredFunctionAccess.RequireCollected(detached.Environment);
        EtsFoundationAccess.Collect();
        BeamStoredFunctionAccess.Require(BeamStoredFunctionAccess.Alive(detached.Binding)
            && BeamStoredFunctionAccess.Alive(detached.Resource));
        await actor.InvokeAsync(async context =>
        {
            FunctionTerm copied = BeamStoredFunctionAccess.Read(
                store,
                context,
                table,
                detached.Slot
            );
            var env = (TupleTerm)copied.Environment.Single();
            BeamStoredFunctionAccess.Require(ReferenceEquals(env.Items[0], env.Items[1]));
            using var resource = runtime.ReferenceResources.AcquireBinary((ReferenceTerm)env.Items[2]);
            BeamStoredFunctionAccess.Require(resource is not null && resource.Value.ToArray().SequenceEqual(BeamStoredFunctionNames.Bytes));
            try
            {
                _ = await copied.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
                throw new InvalidOperationException(BeamStoredFunctionNames.Failure);
            }
            catch (ErlangException failure)
            {
                BeamStoredFunctionAccess.Require(failure.Reason.Equals(Term.A(ErlangErrorReasons.BadArithmetic)));
            }
            EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
        EtsFoundationAccess.Empty(store);
        BeamStoredFunctionAccess.RequireCollected(detached.Binding);
        BeamStoredFunctionAccess.RequireCollected(detached.Resource);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference<object>> RejectNestedFunction(
        ProcessContext context,
        object store,
        Term table,
        string module
    )
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(BeamStoredFunctionNames.Bytes);
        var invalid = new FunctionTerm(0, (_, _) => ValueTask.FromResult<Term>(Nil.Value));
        FunctionTerm source = (FunctionTerm)await context.Runtime.Modules.Call(
            context,
            module,
            BeamClosureHostNames.Make,
            Term.Tuple(resource, invalid)
        );
        var before = EtsFoundationAccess.Snapshot(store);
        bool refused = false;
        try
        {
            EtsFoundationAccess.Store(
                store,
                context,
                table,
                Term.Tuple(source)
            );
        }
        catch (NotSupportedException failure) when (failure.Message == EtsFoundationNames.UnsupportedFunction)
        {
            refused = true;
        }
        BeamStoredFunctionAccess.Require(refused && before.Equals(EtsFoundationAccess.Snapshot(store)));

        return new(resource);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference<object> Function, WeakReference<object> Environment, WeakReference<object> Binding,
        WeakReference<object> Resource, long Slot)> StoreResourceClosure(
            ProcessContext context,
            object store,
            Term table,
            string module
        )
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(BeamStoredFunctionNames.Bytes);
        var shared = Term.Tuple(new BitString(BeamStoredFunctionNames.Bytes));
        var environment = Term.Tuple(shared, shared, resource);
        FunctionTerm function = (FunctionTerm)await context.Runtime.Modules.Call(
            context,
            module,
            BeamClosureHostNames.Make,
            environment
        );
        function = BeamStoredFunctionAccess.RebindEnvironment521(context.Runtime, function, environment);
        _ = BeamStoredFunctionAccess.CallFactory(BeamStoredFunctionNames.CaptureBinding, context.Runtime, function);
        long slot = EtsFoundationAccess.Store(
            store,
            context,
            table,
            Term.Tuple(function)
        );

        var actualRoots = BeamStoredFunctionAccess.StoredRoots515(
            context.Runtime,
            store,
            table,
            slot
        );

        return (new(function), new(environment), actualRoots.Binding, actualRoots.Resource, slot);
    }

    internal static async Task OriginalImageAndPurge()
    {
        await using var runtime = new ProcessRuntime(1);
        PreparedBeamImage first = BeamStoredFunctionAccess.Publish(runtime);
        ModuleCodeImage oldImage = runtime.Modules.CurrentCodeImage(first.Name)!;
        object store = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
        FunctionTerm? original = null;
        long slot = await actor.InvokeAsync(async context =>
        {
            FunctionTerm function = (FunctionTerm)await runtime.Modules.Call(
                context,
                first.Name,
                BeamClosureHostNames.Make,
                Term.I(BeamClosureHostNames.Capture)
            );
            original = function;

            return EtsFoundationAccess.Store(
                store,
                context,
                table,
                Term.Tuple(function)
            );
        });
        PreparedBeamImage second = BeamStoredFunctionAccess.Publish(runtime);
        ModuleCodeImage currentImage = runtime.Modules.CurrentCodeImage(second.Name)!;
        BeamStoredFunctionAccess.Require(!ReferenceEquals(currentImage, oldImage));
        FunctionTerm copy = await actor.Invoke(context => BeamStoredFunctionAccess.Read(
            store,
            context,
            table,
            slot
        ));
        object binding = BeamStoredFunctionAccess.CallFactory(BeamStoredFunctionNames.CaptureBinding, runtime, copy);
        BeamStoredFunctionAccess.Require(ReferenceEquals(
            BeamStoredFunctionAccess.Property(binding, BeamStoredFunctionNames.Execution),
            BeamStoredFunctionAccess.Property(first, BeamStoredFunctionNames.ExecutionIdentity)
        ));
        object session = NifAdmissionHostBridge.Call(runtime.Modules, BeamStoredFunctionNames.PreparePurge, first.Name)!;
        BeamStoredFunctionAccess.Require(ReferenceEquals(BeamStoredFunctionAccess.Property(session, BeamStoredFunctionNames.Image), oldImage));
        try
        {
            Task<Term> pending = await actor.Invoke(context => copy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]).AsTask());
            // Identical committed code shares the original fun entry. Purging
            // the previous image does not suspend its current-image dispatch.
            BeamStoredFunctionAccess.Require((await pending.WaitAsync(BeamClosurePurgeHostNames.Deadline)).Equals(Term.I(BeamClosureHostNames.Result))
                && BeamStoredFunctionAccess.Active(await actor.Ready, oldImage) == 0);
            NifAdmissionHostBridge.Call(
                runtime.Modules,
                BeamStoredFunctionNames.FinishPurge,
                session,
                false
            );
            BeamStoredFunctionAccess.Require((await pending.WaitAsync(BeamClosurePurgeHostNames.Deadline)).Equals(Term.I(BeamClosureHostNames.Result)));
        }
        finally
        {
            if (runtime.Modules.PendingPurge(oldImage) is not null)
                NifAdmissionHostBridge.Call(
                    runtime.Modules,
                    BeamStoredFunctionNames.FinishPurge,
                    session,
                    false
                );
        }
        object retired = NifAdmissionHostBridge.Call(runtime.Modules, BeamStoredFunctionNames.PreparePurge, first.Name)!;
        NifAdmissionHostBridge.Call(
            runtime.Modules,
            BeamStoredFunctionNames.FinishPurge,
            retired,
            true
        );
        await actor.InvokeAsync(async context =>
        {
            Term copiedResult = await copy.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
            Term originalResult = await original!.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
            BeamStoredFunctionAccess.Require(copiedResult.Equals(Term.I(BeamClosureHostNames.Result))
                && originalResult.Equals(Term.I(BeamClosureHostNames.Result))
                && BeamStoredFunctionAccess.Active(context, oldImage) == 0);
            EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
    }
}
