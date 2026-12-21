using Erlang;
namespace Erlang.Tests;

internal static class EtsRenameHostChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsRenameHostNames.Failure);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime runtime,
        ProcessContext context,
        string function,
        params Term[] args
    )
     => runtime.Modules.Call(
         context,
         EtsRenameHostNames.Ets,
         function,
         args
     );

    private static void Register(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsRename418.Register(runtime, runtime.Modules);
    }

    private static async ValueTask BadArgument(Func<Task<Term>> operation)
    {
        bool failed = false;
        try
        {
            await operation();
        }
        catch (ErlangException error)
        {
            failed = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
        }
        Require(failed);
    }

    internal static async Task Basics()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term old = Term.A(EtsRenameHostNames.Old), next = Term.A(EtsRenameHostNames.Next);
            _ = await Call(
                runtime,
                context,
                EtsRenameHostNames.New,
                old,
                Term.List(Term.A(EtsRenameHostNames.Named))
            );
            Term original = await Call(
                runtime,
                context,
                EtsRenameHostNames.Whereis,
                old
            );
            Term? replacement = null, anonymous = null;
            try
            {
                await BadArgument(async () => await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Rename,
                    old,
                    old
                ));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Rename,
                    original,
                    next
                )).Equals(next));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    old
                )).Equals(Term.A(EtsRenameHostNames.Undefined)));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    next
                )).Equals(original));
                _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.New,
                    old,
                    Term.List(Term.A(EtsRenameHostNames.Named))
                );
                replacement = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    old
                );
                _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Insert,
                    original,
                    Term.Tuple(Term.I(EtsRenameHostNames.Key), Term.I(EtsRenameHostNames.Initial))
                );
                _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Insert,
                    replacement,
                    Term.Tuple(Term.I(EtsRenameHostNames.Key), Term.I(EtsRenameHostNames.Replacement))
                );
                anonymous = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.New,
                    next,
                    Nil.Value
                );
                Require(ReferenceEquals(await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Rename,
                    anonymous,
                    old
                ), anonymous));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    old
                )).Equals(replacement));
                await BadArgument(async () => await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Rename,
                    original,
                    old
                ));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    next
                )).Equals(original));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    old
                )).Equals(replacement));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Lookup,
                    original,
                    Term.I(EtsRenameHostNames.Key)
                )).Equals(Term.List(Term.Tuple(Term.I(EtsRenameHostNames.Key), Term.I(EtsRenameHostNames.Initial)))));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Lookup,
                    replacement,
                    Term.I(EtsRenameHostNames.Key)
                )).Equals(Term.List(Term.Tuple(Term.I(EtsRenameHostNames.Key), Term.I(EtsRenameHostNames.Replacement)))));
                _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Delete,
                    original
                );
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    next
                )).Equals(Term.A(EtsRenameHostNames.Undefined)));
                Require((await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Whereis,
                    old
                )).Equals(replacement));
            }
            finally
            {
                if (anonymous is not null) _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Delete,
                    anonymous
                );
                if (replacement is not null) _ = await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Delete,
                    replacement
                );
                try
                {
                    _ = await Call(
                        runtime,
                        context,
                        EtsRenameHostNames.Delete,
                        original
                    );
                }
                catch (ErlangException) { }
            }

            return true;
        });
    }

    internal static async Task Access()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var borrower = new RuntimeNodeFoundationHostActor(runtime);
        foreach (string protection in EtsRenameHostNames.Protections)
        {
            Term old = Term.A(EtsRenameHostNames.Old), next = Term.A(EtsRenameHostNames.Next);
            _ = await owner.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsRenameHostNames.New,
                old,
                Term.List(Term.A(EtsRenameHostNames.Named), Term.A(protection))
            ));
            Term handle = await owner.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsRenameHostNames.Whereis,
                old
            ));
            try
            {
                if (protection == EtsRenameHostNames.Public)
                    Require((await borrower.InvokeAsync(async context => await Call(
                        runtime,
                        context,
                        EtsRenameHostNames.Rename,
                        old,
                        next
                    ))).Equals(next));
                else
                    await BadArgument(() => borrower.InvokeAsync(async context => await Call(
                        runtime,
                        context,
                        EtsRenameHostNames.Rename,
                        old,
                        next
                    )));
            }
            finally
            {
                _ = await owner.InvokeAsync(async context => await Call(
                    runtime,
                    context,
                    EtsRenameHostNames.Delete,
                    handle
                ));
            }
        }
    }

    internal static async Task RetiredName()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var deadOwner = new RuntimeNodeFoundationHostActor(runtime);
        await using var survivor = new RuntimeNodeFoundationHostActor(runtime);
        Term old = Term.A(EtsRenameHostNames.Old), next = Term.A(EtsRenameHostNames.Next);
        _ = await deadOwner.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsRenameHostNames.New,
            next,
            Term.List(Term.A(EtsRenameHostNames.Named))
        ));
        _ = await survivor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsRenameHostNames.New,
            old,
            Term.List(Term.A(EtsRenameHostNames.Named))
        ));
        Term handle = await survivor.InvokeAsync(async context => await Call(
            runtime,
            context,
            EtsRenameHostNames.Whereis,
            old
        ));
        object gate = typeof(ProcessRuntime).GetField(EtsRenameHostNames.Gate, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(runtime)!;
        try
        {
            await survivor.Invoke(context =>
            {
                lock (gate)
                {
                    runtime.Exit(context, deadOwner.Process.Pid, Term.A(EtsRenameHostNames.Kill));
                    // Actual Terminate has retired its group. Retirement cannot reacquire gate yet.
                    var rename = Call(
                        runtime,
                        context,
                        EtsRenameHostNames.Rename,
                        handle,
                        next
                    );
                    Require(rename.IsCompletedSuccessfully && rename.GetAwaiter().GetResult().Equals(next));
                }

                return true;
            });
            await deadOwner.Process.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
            Require((await survivor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsRenameHostNames.Whereis,
                next
            ))).Equals(handle));
        }
        finally
        {
            _ = await survivor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsRenameHostNames.Delete,
                handle
            ));
        }
    }

    internal static async Task Admission()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        int count = runtime.Modules.Exports.Count();
        RuntimeBootstrapEtsRename418.Register(runtime, runtime.Modules);
        Require(count == runtime.Modules.Exports.Count());
        await using var foreign = new ProcessRuntime();
        bool refused = false;
        try
        {
            RuntimeBootstrapEtsRename418.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
        foreign.Modules.Register(
            EtsRenameHostNames.Ets,
            EtsRenameHostNames.Rename,
            2,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        refused = false;
        try
        {
            RuntimeBootstrapEtsRename418.Register(foreign, foreign.Modules);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Require(refused);
    }
}
