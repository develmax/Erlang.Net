using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

internal static class SuspensionAckTraceChecks
{
    internal static async Task Run(bool owned)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        await using var collector = new RuntimeNodeFoundationHostActor(runtime);
        var dead = runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
        await dead.Completion.WaitAsync(Deadline);
        await Configure(
            runtime,
            requester,
            collector,
            Term.A(SuspensionAckAsyncNames.System),
            Term.A(SuspensionAckAsyncNames.Undefined)
        );
        Term missingAck = Term.Tuple(Term.A(SuspensionAckAsyncNames.MissingTag), Term.A(SuspensionAckAsyncNames.BadArgument));
        await requester.InvokeAsync(async context =>
        {
            Term result = await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                SuspensionAckAsyncNames.Suspend,
                dead.Pid,
                Term.List(Term.Tuple(Term.A(SuspensionAckAsyncNames.Asynchronous), Term.A(SuspensionAckAsyncNames.MissingTag)))
            );
            Check(result.Equals(Term.A(SuspensionAckAsyncNames.True)));
            Term? ack = await context.ReceiveAsync<Term>(value => value.Equals(missingAck) ? value : null, Deadline);
            Check(ack is not null && ack.Equals(missingAck));

            return Nil.Value;
        });
        ProcessContext owner = await requester.Ready;
        await RequireTrace(
            collector,
            owner.Self,
            missingAck,
            Term.A(SuspensionAckAsyncNames.System),
            Term.A(SuspensionAckAsyncNames.Undefined)
        );

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var target = runtime.Spawn(async context =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(context.Cancellation);
            await context.ExecutionCheckpoint();

            return Nil.Value;
        });
        try
        {
            await entered.Task.WaitAsync(Deadline);
            await Configure(
                runtime,
                requester,
                collector,
                runtime.NodeAtom,
                target.Pid
            );
            Term liveAck = Term.Tuple(Term.A(SuspensionAckAsyncNames.LiveTag), Term.A(SuspensionAckAsyncNames.Suspended));
            await requester.InvokeAsync(async context =>
            {
                Term result = await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckAsyncNames.Suspend,
                    target.Pid,
                    Term.List(Term.Tuple(Term.A(SuspensionAckAsyncNames.Asynchronous), Term.A(SuspensionAckAsyncNames.LiveTag)))
                );
                Check(result.Equals(Term.A(SuspensionAckAsyncNames.True)));
                release.TrySetResult();
                Term? ack = await context.ReceiveAsync<Term>(value => value.Equals(liveAck) ? value : null, Deadline);
                Check(ack is not null && ack.Equals(liveAck));
                await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckAsyncNames.Resume,
                    target.Pid
                );

                return Nil.Value;
            });
            await RequireTrace(
                collector,
                owner.Self,
                liveAck,
                runtime.NodeAtom,
                target.Pid
            );
            await target.Completion.WaitAsync(Deadline);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private static Task<Term> Configure(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor requester,
        RuntimeNodeFoundationHostActor collector,
        Term sourceNode,
        Term sourcePid
    )
        => requester.InvokeAsync(async context =>
        {
            Term pattern = Term.List(Term.Tuple(
                Term.List(sourceNode, sourcePid, Term.A(SuspensionAckAsyncNames.Wildcard)),
                Nil.Value,
                Term.List(Term.Tuple(Term.A(SuspensionAckAsyncNames.Message), Term.A(SuspensionAckAsyncNames.Whole)))
            ));
            await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                SuspensionAckAsyncNames.TracePattern,
                Term.A(SuspensionAckAsyncNames.TraceReceive),
                pattern
            );
            await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                SuspensionAckAsyncNames.TraceConfigure,
                context.Self,
                Term.A(SuspensionAckAsyncNames.True),
                Term.List(Term.A(SuspensionAckAsyncNames.TraceReceive),
                    Term.Tuple(Term.A(SuspensionAckAsyncNames.Tracer), collector.Process.Pid))
            );

            return (Term)Nil.Value;
        });

    private static async Task RequireTrace(
        RuntimeNodeFoundationHostActor collector,
        Pid receiver,
        Term ack,
        Term sourceNode,
        Term sourcePid
    )
    {
        Term expected = Term.Tuple(
            Term.A(SuspensionAckAsyncNames.TraceConfigure),
            receiver,
            Term.A(SuspensionAckAsyncNames.TraceReceive),
            ack,
            Term.List(sourceNode, sourcePid, ack)
        );
        await collector.InvokeAsync(async context =>
        {
            Term? trace = await context.ReceiveAsync<Term>(value => value, Deadline);
            Check(trace is not null && trace.Equals(expected));

            return Nil.Value;
        });
    }
}
