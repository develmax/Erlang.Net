namespace Erlang.Tests;

internal static class BinarySearchCooperativeHostChecks
{
    internal static async Task Run()
    {
        var failures = new List<Exception>();
        foreach (string function in new[] { BinaryModuleNames.CompilePattern, BinaryModuleNames.Match, BinaryModuleNames.Matches, BinaryModuleNames.Split })
            foreach (bool cancel in new[] { false, true })
                try
                {
                    await Boundary(function, cancel);
                }
                catch (Exception error)
                {
                    failures.Add(new InvalidOperationException(function, error));
                }
        if (failures.Count != 0)
            throw new AggregateException(BinarySearchHostNames.Failure, failures);
    }

    private static async Task Boundary(string function, bool cancel)
    {
        await using var runtime = new ProcessRuntime();
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        await using var cleanup = new RuntimeNodeFoundationHostActor(runtime);
        var continuations = new ListLengthYieldContext();
        var entered = new TaskCompletionSource<Task<Term>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unwound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Term[] arguments = function == BinaryModuleNames.CompilePattern
            ? [Cons.From(Enumerable.Repeat<Term>(new BitString(new byte[BinaryWorkloadNames.NeedleBytes]), BinaryWorkloadNames.NeedleCount))]
            : [new BitString(new byte[BinarySearchHostNames.SubjectBytes]), new BitString([255])];
        long prelude = 0;
        ProcessHandle worker = runtime.Spawn(async context =>
        {
            try
            {
                if (function == BinaryModuleNames.CompilePattern)
                {
                    int remaining = (int)NativeResourceLifetimeAccess.Property(context, BinaryWorkloadNames.Remaining);
                    // Use the independently pinned OTP budget. Cross the old
                    // boundary without yielding, then enter compilation with
                    // exactly the final reduction of the same normal turn.
                    long consumed = (long)NativeResourceLifetimeAccess.Property(context, BinaryWorkloadNames.Cumulative);
                    Require(remaining + consumed == BinaryWorkloadNames.ContextReds);
                    Require(remaining > BinaryWorkloadNames.HalfSlice);
                    for (int i = BinaryWorkloadNames.HalfSlice; i < remaining; i++) await context.ReduceAsync();
                    Require((int)NativeResourceLifetimeAccess.Property(context, BinaryWorkloadNames.Remaining) == BinaryWorkloadNames.HalfSlice);
                    for (int i = 1; i < BinaryWorkloadNames.HalfSlice; i++) await context.ReduceAsync();
                    Require((int)NativeResourceLifetimeAccess.Property(context, BinaryWorkloadNames.Remaining) == 1);
                    prelude = (long)NativeResourceLifetimeAccess.Property(context, BinaryWorkloadNames.Cumulative);
                    Require(prelude == BinaryWorkloadNames.ContextReds - 1);
                }
                Task<Term> operation;
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(continuations);
                try
                {
                    operation = runtime.Modules.Call(
                        context,
                        BinaryModuleNames.Module,
                        function,
                        arguments
                    ).AsTask();
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(previous);
                }
                entered.TrySetResult(operation);

                return await operation;
            }
            catch (Exception failure)
            {
                // Surface a prelude failure directly to the observer.
                entered.TrySetException(failure);
                throw;
            }
            finally
            {
                unwound.TrySetResult();
            }
        });
        Task<Term>? pending = null;
        try
        {
            pending = await entered.Task.WaitAsync(BinarySearchHostNames.Deadline);
            Require(!pending.IsCompleted && !unwound.Task.IsCompleted);
            bool progressed = await observer.InvokeAsync(async context =>
            {
                Require(!pending.IsCompleted);
                Term sampled = await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ProcessInfoNames.Function,
                    worker.Pid,
                    Term.A(ProcessInfoLogicalNames.Reductions)
                );
                Require(sampled is TupleTerm { Items.Count: 2 } sample
                    && sample.Items[1] is Integer reductions
                    && reductions.Value > 0);
                if (function == BinaryModuleNames.CompilePattern)
                    Require(((Integer)((TupleTerm)sampled).Items[1]).Value > prelude);
                if (cancel)
                    runtime.Exit(context, worker.Pid, Term.A(BinarySearchHostNames.Kill));

                return true;
            });
            Require(progressed && !pending.IsCompleted);
            await continuations.ResumeUntil(pending);
            Term reason = await worker.Completion.WaitAsync(BinarySearchHostNames.Deadline);
            await unwound.Task.WaitAsync(BinarySearchHostNames.Deadline);
            Require(!runtime.IsAlive(worker.Pid));
            if (cancel)
            {
                Require(pending.IsCanceled && reason.Equals(Term.A(BinarySearchHostNames.Killed)));
            }
            else
            {
                Require(reason.Equals(Term.A(BinarySearchHostNames.Normal)));
                Term result = await pending;
                if (function == BinaryModuleNames.CompilePattern)
                    Require(result is TupleTerm { Items.Count: 2 } compiled
                        && compiled.Items[0].Equals(Term.A(BinarySearchHostNames.Multiple))
                        && compiled.Items[1] is ResourceReferenceTerm);
                else if (function == BinaryModuleNames.Match)
                    Require(result.Equals(Term.A(BinarySearchHostNames.NoMatch)));
                else if (function == BinaryModuleNames.Matches)
                    Require(result is Nil);
                else
                    Require(result.Equals(Term.List(arguments[0])));
            }
            Term aliveResult = await observer.InvokeAsync(async context =>
                await runtime.Modules.Call(
                    context,
                    BinaryModuleNames.Module,
                    BinaryModuleNames.Match,
                    new BitString([1]),
                    new BitString([2])
                ));
            Require(aliveResult.Equals(Term.A(BinarySearchHostNames.NoMatch)));
        }
        finally
        {
            if (pending is null || !pending.IsCompleted)
            {
                await cleanup.Invoke(context =>
                {
                    runtime.Exit(context, worker.Pid, Term.A(BinarySearchHostNames.Kill));

                    return true;
                });
                if (pending is not null)
                    await continuations.ResumeUntil(pending);
            }
            await worker.Completion.WaitAsync(BinarySearchHostNames.Deadline);
            await unwound.Task.WaitAsync(BinarySearchHostNames.Deadline);
        }
    }

    private static void Require(bool value) => BinarySearchMfaContracts.Require(value);
}
