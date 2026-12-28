using Erlang;
using static Erlang.Term;
using static LinkedCheckNames;
using static ServiceCheckNames;
using static ServerCheckNames;

internal static partial class ServerReplay
{
    private static async ValueTask<Term> Handler(ProcessContext context, LinkedCase test)
    {
        Require(test.Name == WatcherModule);
        var args = test.Probe.Arguments.ToArray();
        switch (test.Probe.Function)
        {
            case StartLink:
                var duplicate = await test.Invoke(context);
                if (duplicate is not TupleTerm { Items: [Atom { Name: Error }, TupleTerm { Items: [Atom { Name: AlreadyStarted }, Pid pid] }] }
                    || !pid.Equals(context.Runtime.WhereIs(WatcherModule)))
                    throw Invalid(duplicate);

                return Tuple(A(Error), Tuple(A(AlreadyStarted), A(Target)));
            case RegisterHandler:
                Require(args is [Atom, Atom { Name: Caller }]);
                args[1] = context.Self;
                Term value = await test.Invoke(context, args);
                Term active = await Call(
                    context,
                    Sys,
                    GetState,
                    A(WatcherModule)
                );
                if (active is not TupleTerm { Items: [Atom { Name: State }, var handlers] }
                    || Cons.Items(handlers).ToArray() is not [TupleTerm { Items: [var registered, ReferenceTerm] }]
                    || !registered.Equals(args[0]))
                    throw Invalid(active);

                return value;
            case HandleCall:
                if (args[0] is not TupleTerm { Items: [Atom { Name: Register }, var id, Atom { Name: Caller }] })
                    throw Invalid(args[0]);
                args[0] = Tuple(A(Register), id, context.Self);
                var response = await test.Invoke(context, args);
                if (response is not TupleTerm { Items: [var reply, var result, TupleTerm { Items: [Atom { Name: State }, var rows] }] })
                    throw Invalid(response);
                var entries = Cons.Items(rows).ToArray();
                int found = 0;
                for (int i = 0; i < entries.Length; ++i)
                {
                    if (entries[i] is TupleTerm { Items: [var name, ReferenceTerm reference] } && name.Equals(id))
                    {
                        Require(await Call(
                            context,
                            DirectCheckNames.ErlangModule,
                            Demonitor,
                            reference
                        )
                            is Atom { Name: ErlangBooleanAtoms.True });
                        entries[i] = Tuple(id, A(MonitorRef));
                        ++found;
                    }
                }
                Require(found == 1);

                return Tuple(reply, result, Tuple(A(State), Cons.From(entries)));
            default:
                throw Invalid();
        }
    }

    private static async ValueTask<Term> Tcp(ProcessContext context, LinkedCase test)
    {
        Require(test.Name == TcpModule && test.Probe.Function == Init);
        Term answer = await test.Invoke(context);
        if (answer is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items: [var flags, var children] }] }
            || Cons.Items(children).ToArray() is not [var first, var second, TupleTerm
            {
                Items: [var id,
                TupleTerm { Items: [var mod, Atom { Name: StartLink }, var args] }, var restart, var timeout, var type, var modules]
            }]
            || Cons.Items(args).ToArray() is not [TupleTerm { Items: [Pid self, Nil] }] || !self.Equals(context.Self))
            throw Invalid(answer);
        Term worker = Tuple(
            id,
            Tuple(mod, A(StartLink), List(Tuple(A(Caller), Nil.Value))),
            restart,
            timeout,
            type,
            modules
        );

        return Tuple(A(Ok), Tuple(flags, List(first, second, worker)));
    }

    private static async ValueTask<Term> Identities(ProcessContext context, LinkedCase test)
    {
        Require(test.Name == TftpModule && test.Probe.Function == Init);
        Term answer = await test.Invoke(context);
        if (answer is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items: [var flags, var children] }] })
            throw Invalid(answer);
        var seen = new HashSet<Term>();
        var normalized = new List<Term>();
        foreach (Term child in Cons.Items(children))
        {
            if (child is not TupleTerm
                {
                    Items: [TupleTerm { Items: [Atom { Name: Tftpd }, Integer id] },
                var start, var restart, var time, var type, var modules]
                } || id.Value.Sign != 1 || !seen.Add(id))
                throw Invalid(child);
            normalized.Add(Tuple(
                Tuple(A(Tftpd), A(Positive)),
                start,
                restart,
                time,
                type,
                modules
            ));
        }

        return Tuple(A(Ok), Tuple(flags, Cons.From(normalized)));
    }

    private static async ValueTask<Term> Tftp(ProcessContext context, LinkedCase test)
    {
        Require(test.Probe.Module == TftpModule && test.Name is ControlCheckNames.Empty or Present);
        Term start = await Call(
            context,
            TftpModule,
            StartLink,
            Nil.Value
        );
        if (start is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] } || !pid.Equals(context.Runtime.WhereIs(TftpModule)))
            throw Invalid(start);
        try
        {
            var target = context.Self;
            if (test.Name == Present)
            {
                Term spec = Tuple(
                    A(Worker),
                    Tuple(A(GenEvent), A(StartLink), Nil.Value),
                    A(Transient),
                    I(1000),
                    A(Worker),
                    List(A(GenEvent))
                );
                Term installed = await Call(
                    context,
                    Supervisor,
                    AddChild,
                    pid,
                    spec
                );
                if (installed is not TupleTerm { Items: [Atom { Name: Ok }, Pid worker] } || !context.Runtime.IsAlive(worker))
                    throw Invalid(installed);
                target = worker;
            }
            Term value;
            if (test.Probe.Function == StopChild)
                value = await test.Invoke(context, [target]);
            else
            {
                value = await test.Invoke(context);
                if (test.Name == Present)
                {
                    Require(value.Equals(List(Tuple(A(Tftpd), target))));
                    value = List(Tuple(A(Tftpd), A(Target)));
                }
            }

            return Tuple(value, await Call(
                context,
                Supervisor,
                CountChildren,
                pid
            ));
        }
        finally
        {
            Require(await Call(
                context,
                Supervisor,
                Stop,
                pid
            ) is Atom { Name: Ok });
        }
    }

    private static async ValueTask<Term> Handshake(ProcessContext context, LinkedCase test)
    {
        if (test.Name != DtlsModule || test.Fixture is not TupleTerm
            {
                Items: [
            Atom { Name: DtlsModule or DtlsDist } name, Atom { Name: Accept or Refuse } mode]
            })
            throw Invalid();

        var done = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var actor = context.Runtime.Spawn(async receiver =>
        {
            try
            {
                var call = await receiver.ReceiveAsync<TupleTerm>(
                    input => input is TupleTerm { Items: [Atom { Name: GenCall }, _, _] } item ? item : null,
                    Deadline
                );
                if (call is null || call.Items[2] is not TupleTerm { Items: [Atom { Name: AddChild }, var args] }
                    || Cons.Items(args).ToArray() is not [Pid caller, var spawn] || !caller.Equals(context.Self))
                    throw Invalid(call);
                Term reply = mode.Name == Accept ? Tuple(A(Ok), receiver.Self) : Tuple(A(Error), A(Refused));
                await Call(
                    receiver,
                    GenServer,
                    Reply,
                    call.Items[1],
                    reply
                );
                Term options = A(None);
                if (mode.Name == Accept)
                {
                    var message = await receiver.ReceiveAsync<TupleTerm>(
                        input => input is TupleTerm { Items: [Pid, Atom { Name: Options }, _] } item ? item : null,
                        Deadline
                    );
                    if (message is null || !message.Items[0].Equals(caller))
                        throw Invalid(message);
                    options = message.Items[2];
                }
                done.TrySetResult(Tuple(spawn, options));
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        context.Runtime.Register(name.Name, actor.Pid);
        try
        {
            var result = await test.Invoke(context).AsTask().WaitAsync(Deadline);
            var details = (TupleTerm)await done.Task.WaitAsync(Deadline);
            if (mode.Name == Accept)
            {
                Require(result.Equals(Tuple(A(Ok), actor.Pid)));
                result = Tuple(A(Ok), A(Target));
            }

            return Tuple(result, details.Items[0], details.Items[1]);
        }
        finally
        {
            await actor.Completion.WaitAsync(Deadline);
        }
    }
}
