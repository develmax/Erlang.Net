using Erlang.Compiler;
using System.Reflection;

namespace Erlang.Tests;

internal static class CheckProcessCodeHostChecks
{
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(CheckProcessCodeHostNames.Failure);
    }

    private static Task<Term> Query(ProcessRuntime owner, RuntimeNodeFoundationHostActor actor, string module)
        => actor.InvokeAsync(context => owner.Modules.Call(
            context,
            CheckProcessCodeHostNames.Module,
            CheckProcessCodeHostNames.Function,
            Term.A(module)
        ).AsTask());

    internal static async Task Bindings()
    {
        await using var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeBootstrapCheckProcessCode423.Register(runtime, registry);
            RuntimeBootstrapCheckProcessCode423.Register(runtime, registry);
        });
        var native = typeof(ModuleRegistry).GetMethod(
            CheckProcessCodeHostNames.NativeEntry,
            BindingFlags.NonPublic | BindingFlags.Instance,
            [typeof(string), typeof(string), typeof(int)]
        )!
            .CreateDelegate<Func<string, string, int, bool>>(runtime.Modules);
        Require(native(CheckProcessCodeHostNames.Module, CheckProcessCodeHostNames.Function, 1));
        Require(runtime.Modules.SourceOwner(CheckProcessCodeHostNames.Module, CheckProcessCodeHostNames.Function, 1) is null);
        bool rejected = false;
        try
        {
            RuntimeBootstrapCheckProcessCode423.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Require(rejected);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Require((await Query(runtime, actor, CheckProcessCodeHostNames.Missing)).Equals(Term.A(CheckProcessCodeHostNames.False)));
        bool cancelled = false;
        try
        {
            await actor.InvokeAsync(async context =>
            {
                DirtyNativeAccess.Cancel(context);

                return await runtime.Modules.Call(
                    context,
                    CheckProcessCodeHostNames.Module,
                    CheckProcessCodeHostNames.Function,
                    Term.A(CheckProcessCodeHostNames.Missing)
                );
            });
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        Require(cancelled);
    }

    internal static Task Ownership() => Held(false);

    internal static Task Exit() => Held(true);

    private static async Task Held(bool kill)
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapCheckProcessCode423.Register(runtime, registry));
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        runtime.Modules.Register(
            CheckProcessCodeHostNames.Callback,
            CheckProcessCodeHostNames.Hold,
            0,
            async (context, _) =>
            {
                entered.TrySetResult(context);
                await release.Task.WaitAsync(context.Cancellation);
                Term value = await runtime.Modules.Call(
                    context,
                    CheckProcessCodeHostNames.Module,
                    CheckProcessCodeHostNames.Function,
                    Term.A(CheckProcessCodeHostNames.Subject)
                );
                result.TrySetResult(value);

                return value;
            }
        );
        new Parser(CheckProcessCodeHostSource.First).ParseModule().Register(runtime.Modules);
        var first = runtime.Modules.CurrentCodeImage(CheckProcessCodeHostNames.Subject)!;
        var sourceResult = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle target = runtime.Spawn(async context =>
        {
            Term value = await runtime.Modules.Call(context, CheckProcessCodeHostNames.Subject, CheckProcessCodeHostNames.Run);
            sourceResult.TrySetResult(value);

            return value;
        });
        try
        {
            ProcessContext targetContext = await entered.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
            Require(!runtime.Modules.IsExecutingOldCode(targetContext, CheckProcessCodeHostNames.Subject));
            Require(runtime.Modules.DeleteModule(CheckProcessCodeHostNames.Subject).Equals(Term.A(CheckProcessCodeHostNames.True)));
            new Parser(CheckProcessCodeHostSource.Second).ParseModule().Register(runtime.Modules);
            Require(!ReferenceEquals(first, runtime.Modules.CurrentCodeImage(CheckProcessCodeHostNames.Subject)));
            Require(runtime.Modules.IsExecutingOldCode(targetContext, CheckProcessCodeHostNames.Subject));
            Require((await Query(runtime, controller, CheckProcessCodeHostNames.Subject)).Equals(Term.A(CheckProcessCodeHostNames.False)));
            if (kill)
            {
                await controller.Invoke(context =>
                {
                    runtime.Exit(context, target.Pid, Term.A(CheckProcessCodeHostNames.Kill));

                    return true;
                });
            }
            else
            {
                release.TrySetResult();
                Require((await result.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline)).Equals(Term.A(CheckProcessCodeHostNames.True)));
            }
            Term completion = await target.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
            if (!kill) Require(completion.Equals(Term.A(CheckProcessCodeHostNames.Normal)));
            if (!kill) Require((await sourceResult.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline))
                .Equals(Term.A(CheckProcessCodeHostNames.First)));
            var unwound = (TaskCompletionSource)typeof(ProcessContext).GetProperty(
                CheckProcessCodeHostNames.Unwound,
                BindingFlags.NonPublic | BindingFlags.Instance
            )!.GetValue(targetContext)!;
            await unwound.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
            Require(!runtime.Modules.IsExecutingOldCode(targetContext, CheckProcessCodeHostNames.Subject));
            Require((await Query(runtime, controller, CheckProcessCodeHostNames.Subject)).Equals(Term.A(CheckProcessCodeHostNames.False)));
        }
        finally
        {
            release.TrySetResult();
            await target.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
        }
    }
}
