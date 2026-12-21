using System.Runtime.CompilerServices;
using Erlang;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    internal static async Task SourceRootsAndRelease()
    {
        foreach (EtsCompressedEnding ending in Enum.GetValues<EtsCompressedEnding>())
        {
            await using var runtime = new ProcessRuntime(1);
            Install(runtime);
            PreparedBeamImage prepared = BeamStoredFunctionAccess.Publish(runtime);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            object storage = EtsFoundationAccess.Get(runtime);
            Term table = await Create(runtime, actor, EtsCompressedTestNames.Kinds[0]);
            var roots = await actor.InvokeAsync(context => StoreDetached442(context, table, prepared.Name));
            BeamStoredFunctionAccess.RequireCollected(roots.Function);
            BeamStoredFunctionAccess.RequireCollected(roots.Environment);
            Require(BeamStoredFunctionAccess.Alive(roots.Binding) && BeamStoredFunctionAccess.Alive(roots.Resource));
            await actor.InvokeAsync(context => ReadDetached442(context, table));
            Require(!actor.Process.Completion.IsCompleted && (int)EtsFoundationAccess.Snapshot(storage)[0]! == 1);
            if (ending == EtsCompressedEnding.Delete)
                await actor.InvokeAsync(async context => await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Delete,
                    table
                ));
            else if (ending == EtsCompressedEnding.OwnerExit)
                await actor.DisposeAsync();
            else
            {
                await runtime.DisposeAsync();
            }
            EtsFoundationAccess.Empty(storage, closed: ending == EtsCompressedEnding.RuntimeClose);
            BeamStoredFunctionAccess.RequireCollected(roots.Binding);
            BeamStoredFunctionAccess.RequireCollected(roots.Resource);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference<object> Function, WeakReference<object> Environment,
        WeakReference<object> Binding, WeakReference<object> Resource)> StoreDetached442(
            ProcessContext context, Term table, string module)
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(BeamStoredFunctionNames.Bytes);
        var shared = Term.Tuple(new BitString(BeamStoredFunctionNames.Bytes));
        var environment = Term.Tuple(shared, shared, resource);
        var function = (FunctionTerm)await context.Runtime.Modules.Call(
            context,
            module,
            BeamClosureHostNames.Make,
            environment
        );
        function = BeamStoredFunctionAccess.RebindEnvironment521(context.Runtime, function, environment);
        _ = BeamStoredFunctionAccess.CallFactory(BeamStoredFunctionNames.CaptureBinding, context.Runtime, function);
        // Observe the storage kernel before a public copy_struct boundary.
        await (ValueTask<Term>)EtsFoundationAccess.Invoke(
            EtsFoundationAccess.Get(context.Runtime),
            EtsKeyKernelNames.Insert,
            context,
            table,
            Term.Tuple(function, Term.I(EtsCompressedTestNames.KeyField))
        )!;

        var actualRoots = BeamStoredFunctionAccess.StoredRoots515(context.Runtime, EtsFoundationAccess.Get(context.Runtime), table);

        return (new(function), new(environment), actualRoots.Binding, actualRoots.Resource);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<bool> ReadDetached442(ProcessContext context, Term table)
    {
        var rows = (Cons)EtsFoundationAccess.Invoke(
            EtsFoundationAccess.Get(context.Runtime),
            EtsKeyKernelNames.Lookup,
            context,
            table,
            Term.I(EtsCompressedTestNames.KeyField)
        )!;
        var function = (FunctionTerm)((TupleTerm)rows.Head).Items[EtsCompressedTestNames.ValueField - 1];
        var environment = (TupleTerm)function.Environment.Single();
        Require(ReferenceEquals(environment.Items[0], environment.Items[1]));
        using var binary = context.Runtime.ReferenceResources.AcquireBinary((ReferenceTerm)environment.Items[2]);
        Require(binary is not null && binary.Value.ToArray().SequenceEqual(BeamStoredFunctionNames.Bytes));
        bool raised = false;
        try
        {
            await function.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArithmetic)))
        {
            raised = true;
        }
        Require(raised);

        return true;
    }
}
