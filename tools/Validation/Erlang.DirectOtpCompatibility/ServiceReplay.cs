using Erlang;
using static Erlang.Term;
using static LinkedCheckNames;
using static ServiceCheckNames;

internal static class ServiceReplay
{
    private static ValueTask<Term> Call(
        ProcessContext context,
        string module,
        string function,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        module,
        function,
        args
    );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidDataException(DirectCheckNames.Invalid);
    }

    internal static async ValueTask Configure(ProcessContext context)
    {
        Term table = await Call(
            context,
            ConfigModule,
            ControlCheckNames.New,
            A(RuntimeTable)
        );
        try
        {
            var threshold = new MapTerm(new Dictionary<Term, Term> { [A(Level)] = A(Emergency) });
            Require(await Call(
                context,
                ConfigModule,
                Set,
                table,
                A(Primary),
                threshold
            ) is Atom { Name: Ok });
        }
        finally
        {
            Require(await Call(
                context,
                ControlCheckNames.Ets,
                ControlCheckNames.Delete,
                table
            ) is Atom { Name: ErlangBooleanAtoms.True });
        }
    }

    internal static async ValueTask<Term> Configuration(ProcessContext context, LinkedCase test)
    {
        Require(test.Probe.Module == ConfigModule && test.Name == ConfigTable);
        var name = A(ConfigTable);
        if (test.Probe.Function == ControlCheckNames.New)
        {
            var created = await test.Invoke(context);
            Require((await Call(
                context,
                ControlCheckNames.Ets,
                Where,
                name
            )).Equals(created));
            Require((await Call(
                context,
                ControlCheckNames.Ets,
                Info,
                created,
                A(Name)
            )).Equals(name));

            return name;
        }
        var args = test.Probe.Arguments.ToArray();
        if (args is [Atom { Name: TableToken }, ..])
            args[0] = await Call(
                context,
                ControlCheckNames.Ets,
                Where,
                name
            );

        return await test.Invoke(context, args);
    }

    private static async ValueTask<Term[]> Keys(ProcessContext context)
    {
        Term snapshot = await Call(context, Persistent, Get);
        var keys = new List<Term>();
        foreach (var pair in Cons.Items(snapshot))
        {
            if (pair is TupleTerm { Items: [TupleTerm { Items: [Atom { Name: ConfigModule }, Atom module] } key, _] }
                && TestModules.Contains(module.Name, StringComparer.Ordinal))
                keys.Add(key);
        }
        Require(keys.Count == TestModules.Length);

        return keys.ToArray();
    }

    internal static async ValueTask<Term> FailingLevel(ProcessContext context, LinkedCase test)
    {
        Require(test.Probe.Module == ConfigModule && test.Probe.Function == GetLevel);
        var names = Cons.From(TestModules.Select(name => A(name)));
        Require(await Call(
            context,
            ConfigModule,
            SetLevel,
            names,
            A(Notice)
        ) is Atom { Name: Ok });
        try
        {
            int index = test.Name switch
            {
                First => 0,
                Second => 1,
                Third => 2,
                _ => throw new InvalidDataException(DirectCheckNames.Invalid)
            };
            var before = await Keys(context);
            Require(await Call(
                context,
                Persistent,
                Put,
                before[index],
                A(Undefined)
            ) is Atom { Name: Ok });
            var after = await Keys(context);
            Require(before.SequenceEqual(after));

            return await test.Invoke(context);
        }
        finally
        {
            Require(await Call(
                context,
                ConfigModule,
                UnsetLevel,
                names
            ) is Atom { Name: Ok });
        }
    }

    internal static async ValueTask<Term> Alarms(ProcessContext context, LinkedCase test)
    {
        Require(test.Probe.Module == Alarm);
        bool starting = test.Probe.Function == StartLink;
        var result = starting ? await test.Invoke(context) : await Call(context, Alarm, StartLink);
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] } || !pid.Equals(context.Runtime.WhereIs(Alarm)))
            throw new InvalidDataException(DirectCheckNames.Mismatch + result);
        try
        {
            Term value = A(Ok);
            if (!starting)
            {
                Require(await Call(
                    context,
                    Alarm,
                    SetAlarm,
                    Tuple(A(First), I(1))
                ) is Atom { Name: Ok });
                Require(await Call(
                    context,
                    Alarm,
                    SetAlarm,
                    Tuple(A(Second), I(2))
                ) is Atom { Name: Ok });
                if (test.Probe.Function == DeleteHandler)
                    Require(await Call(
                        context,
                        Alarm,
                        AddHandler,
                        A(CommonTest)
                    ) is Atom { Name: Ok });
                value = await test.Invoke(context);
            }
            var state = await Call(context, Alarm, GetAlarms);
            var handlers = await Call(
                context,
                GenEvent,
                Handlers,
                pid
            );

            return Tuple(value, state, handlers);
        }
        finally
        {
            Require(await Call(
                context,
                GenEvent,
                Stop,
                pid
            ) is Atom { Name: Ok });
        }
    }

    internal static async ValueTask<Term> Transport(ProcessContext context, LinkedCase test)
    {
        var parent = await Call(context, TransportSupervisor, StartLink);
        if (parent is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
            throw new InvalidDataException(DirectCheckNames.Mismatch + parent);
        try
        {
            var result = await test.Invoke(context);
            if (result is not TupleTerm { Items: [Atom { Name: Ok }, Pid last] })
                throw new InvalidDataException(DirectCheckNames.Mismatch + result);
            var children = await Call(
                context,
                Supervisor,
                WhichChildren,
                pid
            );
            var identities = new List<Term>();
            foreach (var item in Cons.Items(children))
            {
                if (item is not TupleTerm { Items: [Atom name, Pid child, Atom { Name: Supervisor } type, var modules] })
                    throw new InvalidDataException(DirectCheckNames.Mismatch + item);
                Require(identities.Count > 0 || child.Equals(last));
                Require(context.Runtime.IsAlive(child) && context.Runtime.WhereIs(name.Name).Equals(child));
                Require(await Call(
                    context,
                    Supervisor,
                    WhichChildren,
                    child
                ) is Nil);
                identities.Add(Tuple(name, type, modules));
            }
            Require(identities.Count != 0);

            return Tuple(A(Ok), Cons.From(identities));
        }
        finally
        {
            Require(await Call(
                context,
                Supervisor,
                Stop,
                pid
            ) is Atom { Name: Ok });
            Require(!context.Runtime.IsAlive(pid));
        }
    }

    // The manager passes its own pid into the network interface startup
    // arguments. Only replace that field after checking the actual sender.
    private static Term RequestIdentity(LinkedCase test, Term request, Pid caller)
    {
        if (test.Name != Manager || test.Probe.Function != Network
            || request is not TupleTerm { Items: [Atom { Name: AddChild } op, TupleTerm spec] })
            return request;
        if (spec.Items is not [var id, TupleTerm { Items: [var module, Atom { Name: StartLink } start, var arguments] }, var restart, var timeout, var type, var modules]
            || Cons.Items(arguments).ToArray() is not [Pid identity, var store] || !identity.Equals(caller))
            throw new InvalidDataException(DirectCheckNames.Mismatch + request);

        return Tuple(op, Tuple(
            id,
            Tuple(module, start, List(A(Caller), store)),
            restart,
            timeout,
            type,
            modules
        ));
    }

    internal static async ValueTask<Term> Exchange(ProcessContext context, LinkedCase test)
    {
        var replies = test.Replies ?? throw new InvalidDataException(DirectCheckNames.Invalid);
        var requests = new List<Term>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var actor = context.Runtime.Spawn(async receiver =>
        {
            foreach (Term reply in replies)
            {
                var message = await receiver.ReceiveAsync<TupleTerm>(
                    input => input is TupleTerm { Items: [Atom { Name: GenCall }, _, _] } call ? call : null,
                    Deadline
                );
                if (message is null)
                    throw new TimeoutException();
                requests.Add(message.Items[2]);
                await Call(
                    receiver,
                    GenServer,
                    Reply,
                    message.Items[1],
                    reply
                );
            }
            await done.Task.WaitAsync(Deadline);

            return Nil.Value;
        });
        context.Runtime.Register(test.Name, actor.Pid);
        try
        {
            var value = await test.Invoke(context).AsTask().WaitAsync(Deadline);
            Require(requests.Count == replies.Length);

            return Tuple(value, Cons.From(requests.Select(request => RequestIdentity(test, request, context.Self))));
        }
        finally
        {
            context.Runtime.Unregister(test.Name);
            done.TrySetResult();
            await actor.Completion.WaitAsync(Deadline);
        }
    }
}
