using static Erlang.Tests.GenContractNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class GenContractChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(WaitPosition, WaitInstruction);
        test(Requests, () => Strict(ReplyLifetime));
        test(Collections, () => Strict(RequestIds));
        test(Servers, () => Strict(MonitoredServer));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static async Task<ProcessRuntime> Start(bool original)
    {
        var choices = Dependencies.Select(name => original && name == Module
            ? RuntimeModuleSelection.BeamWithRegistryImports(
                name,
                LibraryProcessHostChecks.Read(name + LibraryProcessNames.Beam),
                Dependencies
            )
            : RuntimeModuleSelection.Managed(name));

        return await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices.ToArray()),
            new RuntimeLibraryStartupOptions { ManagedOnly = !original },
            CancellationToken.None
        );
    }

    private static async Task Strict(Func<ProcessContext, Task> contract)
    {
        await using var runtime = await Start(false);
        var modules = runtime.LibrarySelection.Modules;
        Require(modules.Count == Dependencies.Length && modules.All(module => module.Backend == RuntimeModuleBackend.Managed));
        Require(modules.Single(module => module.Module == Module).Exports.Count == GenExportCount);
        Require(modules.Single(module => module.Module == ProcLib).Exports.Count == ProcLibExportCount);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await contract(context);
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Gen(ProcessContext context, string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            Module,
            name,
            arguments
        );

    private static async Task WaitInstruction()
    {
        foreach (bool original in new[] { false, true })
        {
            await using var runtime = await Start(original);
            Require((runtime.Modules.SourceOwner(Module, WaitResponse, 2) is not null) == original);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async c =>
            {
                try
                {
                    await Gen(
                        c,
                        WaitResponse,
                        A(Mark),
                        new FloatTerm(0.25)
                    );
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Require(error.ExceptionClass == ErlangExceptionClasses.Error);
                    Equal(error.Reason, A(ErlangErrorReasons.TimeoutValue));
                    Equal(
                        ((Cons)error.StackTraceTerm).Head,
                        Tuple(
                            A(Module),
                            A(WaitResponse),
                            I(2),
                            List(
                            Tuple(A(ErlangSourceLocationNames.File), String(WaitFile)),
                            Tuple(A(ErlangSourceLocationNames.Line), I(WaitLine))
                        )
                        )
                    );
                }

                return true;
            });
            if (!original)
                runtime.AssertManagedOnly();
        }
    }

    private static async Task<Term> ReceiveFrom(ProcessContext c, Pid caller, Term reference)
    {
        Term? message = await c.ReceiveAsync<Term>(
            value => value is TupleTerm { Items: [Atom { Name: CallLabel }, _, _] } ? value : null,
            Deadline
        );
        var from = ((TupleTerm)message!).Items[1];
        Equal(from, Tuple(caller, new Cons(A(Alias), reference)));

        return from;
    }

    private static async Task ReplyLifetime(ProcessContext c)
    {
        await using var server = new RuntimeNodeFoundationHostActor(c.Runtime);
        var target = (await server.Ready.WaitAsync(Deadline)).Self;
        // OTP does not install a monitor or reply alias on a self-monitor.
        var selfId = await Gen(
            c,
            SendRequest,
            c.Self,
            A(CallLabel),
            I(1)
        );
        var ownFrom = await ReceiveFrom(c, c.Self, selfId);
        Equal(await Gen(
            c,
            Reply,
            ownFrom,
            I(2)
        ), A(Ok));
        Equal(await Gen(
            c,
            WaitResponse,
            selfId,
            I(0)
        ), A(TimeoutAtom));
        c.Runtime.Send(c.Self, A(Mark));
        foreach (bool abandon in new[] { false, true })
        {
            var id = await Gen(
                c,
                SendRequest,
                target,
                A(CallLabel),
                I(1)
            );
            var from = await server.InvokeAsync(other => ReceiveFrom(other, c.Self, id));
            Equal(await Gen(
                c,
                abandon ? ReceiveResponse : WaitResponse,
                id,
                I(0)
            ), A(TimeoutAtom));
            Equal(await c.Runtime.Modules.Call(c, ErlangModule, GarbageCollect), A(ErlangBooleanAtoms.True));
            Equal(await server.InvokeAsync(other => Gen(
                other,
                Reply,
                from,
                I(2)
            ).AsTask()), A(Ok));
            Equal(
                await Gen(
                    c,
                    WaitResponse,
                    id,
                    I(0)
                ),
                abandon ? A(TimeoutAtom) : Tuple(A(Reply), I(2))
            );
            Equal(await server.InvokeAsync(other => Gen(
                other,
                Reply,
                from,
                I(3)
            ).AsTask()), A(Ok));
            Require(c.Mailbox.Count == 1);
        }
        var missing = await Gen(
            c,
            SendRequest,
            A(Missing),
            A(CallLabel),
            I(1)
        );
        Equal(await Gen(
            c,
            ReceiveResponse,
            missing,
            I(0)
        ), Tuple(A(Error), Tuple(A(NoProcess), A(Missing))));
        Equal((await c.ReceiveAsync<Term>(value => value, Deadline))!, A(Mark));
    }

    private static async Task RequestIds(ProcessContext c)
    {
        await using var server = new RuntimeNodeFoundationHostActor(c.Runtime);
        var target = (await server.Ready.WaitAsync(Deadline)).Self;
        var empty = await Gen(c, Reqs);
        var yes = A(ErlangBooleanAtoms.True);
        var no = A(ErlangBooleanAtoms.False);
        Equal(await Gen(
            c,
            CheckResponse,
            A(Mark),
            empty,
            yes
        ), A(NoRequest));
        foreach (bool abandon in new[] { false, true })
        {
            var ids = await Gen(
                c,
                SendRequest,
                target,
                A(CallLabel),
                I(7),
                A(Label),
                empty
            );
            var pair = (TupleTerm)((Cons)await Gen(c, ReqList, ids)).Head;
            var id = pair.Items[0];
            Equal(pair.Items[1], A(Label));
            var from = await server.InvokeAsync(other => ReceiveFrom(other, c.Self, id));
            try
            {
                await Gen(
                    c,
                    ReqAdd,
                    id,
                    I(1),
                    ids
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
            }
            Equal(await Gen(
                c,
                abandon ? ReceiveResponse : WaitResponse,
                ids,
                I(0),
                no
            ), A(TimeoutAtom));
            Equal(await server.InvokeAsync(other => Gen(
                other,
                Reply,
                from,
                I(14)
            ).AsTask()), A(Ok));
            var expected = Tuple(Tuple(A(Reply), I(14)), A(Label), empty);
            Equal(await Gen(
                c,
                WaitResponse,
                ids,
                I(0),
                yes
            ), abandon ? A(TimeoutAtom) : expected);
            Require(c.Mailbox.Count == 0);
        }
    }

    private static async Task MonitoredServer(ProcessContext c)
    {
        var registry = c.Runtime.Modules;
        registry.Register(
            Behavior,
            Init,
            1,
            (_, args) => ValueTask.FromResult<Term>(Tuple(A(Ok), args[0]))
        );
        registry.Register(
            Behavior,
            HandleCall,
            3,
            (_, args) =>
            ValueTask.FromResult<Term>(Tuple(A(Reply), Tuple(args[0], args[2]), args[2]))
        );
        var name = Tuple(A(Local), A(Server));

        ValueTask<Term> StartChild() => registry.Call(
            c,
            GenServer,
            StartMonitor,
            name,
            A(Behavior),
            I(11),
            Nil.Value
        );
        var started = (TupleTerm)await StartChild();
        Equal(started.Items[0], A(Ok));
        var pair = (TupleTerm)started.Items[1];
        var pid = (Pid)pair.Items[0];
        var monitor = (ReferenceTerm)pair.Items[1];
        Equal(await StartChild(), Tuple(A(Error), Tuple(A(AlreadyStarted), pid)));
        Equal(await Gen(
            c,
            Call,
            A(Server),
            A(CallLabel),
            I(7),
            A(Infinity)
        ), Tuple(A(Ok), Tuple(I(7), I(11))));
        Equal(await Gen(c, Stop, pid), A(Ok));
        var down = Tuple(
            A(ProcessMessageTags.MonitorDown),
            monitor,
            A(ProcessMonitorKinds.Process),
            pid,
            A(ProcessExitReasons.Normal)
        );
        Equal((await c.ReceiveAsync<Term>(value => value, Deadline))!, down);
        Require(!c.Runtime.IsAlive(pid));
    }
}
