using Erlang;
using static Erlang.Term;
using static LinkedCheckNames;
using static ServiceCheckNames;
using static ServerCheckNames;

internal static partial class ServerReplay
{
    private static InvalidDataException Invalid(Term? value = null) => new(DirectCheckNames.Invalid + value);

    private static void Require(bool condition)
    {
        if (!condition)
            throw Invalid();
    }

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

    internal static void AddHost(HashSet<string> declared, List<RuntimeModuleSelection> options)
    {
        declared.UnionWith(ServiceModules);
        declared.Add(GenEvent);
        declared.Add(Logger);
        declared.UnionWith(ConfigLibrary);
        options.Add(RuntimeModuleSelection.Managed(ConfigModule, ConfigLibrary));
        if (options.Any(module => module.Module == Megaco))
        {
            declared.Add(TimerModule);
            options.Add(RuntimeModuleSelection.Managed(MiscSupervisor, [Supervisor, TimerModule]));
            options.Add(RuntimeModuleSelection.Managed(TransSupervisor, [Supervisor, TimerModule]));
        }
        if (options.Any(module => module.Module == TcpModule))
            options.Add(RuntimeModuleSelection.Managed(AcceptSupervisor, [Supervisor]));
        if (declared.Remove(Calendar))
        {
            declared.UnionWith(CalendarLibrary);
            options.Add(RuntimeModuleSelection.Managed(Calendar, CalendarLibrary));
        }
        if (declared.Contains(Rpc))
        {
            declared.Add(Erpc);
            declared.Add(MonitorCheckNames.Network);
        }
    }

    private static async ValueTask<Pid> StartNamed(
        ProcessContext context,
        string module,
        string start,
        string name
    )
    {
        Term result = await Call(context, module, start);
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] }
            || !pid.Equals(context.Runtime.WhereIs(name)) || !context.Runtime.IsAlive(pid))
            throw Invalid(result);

        return pid;
    }

    internal static async ValueTask Configure(ProcessContext context, string module)
    {
        context.TrapExits = true;
        await ServiceReplay.Configure(context);
        switch (module)
        {
            case DebuggerModule:
                await StartNamed(
                    context,
                    Rpc,
                    Start,
                    Rex
                );
                break;
            case ManagerCheckNames.SslDistribution:
            case AdminModule:
                Require(LocalApplicationHost.Attach(context.Runtime) is not null);
                break;
            case WatcherModule:
                await Call(
                    context,
                    ConfigModule,
                    ControlCheckNames.New,
                    A(Logger)
                );
                await StartNamed(
                    context,
                    module,
                    StartLink,
                    module
                );
                break;
        }
    }

    internal static async ValueTask Close(ProcessContext context, string module)
    {
        switch (module)
        {
            case DebuggerModule:
                Require(await Call(context, Rpc, Stop) is Atom { Name: Stopped });
                break;
            case WatcherModule:
                Require(await Call(
                    context,
                    GenServer,
                    Stop,
                    A(module)
                ) is Atom { Name: Ok });
                break;
        }
    }

    internal static ValueTask<Term> Observe(ProcessContext context, LinkedCase test) => test.Kind switch
    {
        Rollback => FailedStart(context, test),
        Cache => Session(context, test),
        ServerCheckNames.Environment => Configuration(context, test),
        Debugger => DebuggerTable(context, test),
        Watcher => Handler(context, test),
        Dtls => Handshake(context, test),
        TcpInit => Tcp(context, test),
        Unique => Identities(context, test),
        Worker => Tftp(context, test),
        _ => throw Invalid()
    };

    private static async ValueTask<Term> FailedStart(ProcessContext context, LinkedCase test)
    {
        string[] names = Cons.Items(test.Fixture ?? throw Invalid()).Cast<Atom>().Select(a => a.Name).ToArray();
        Require(names.Length > 0 && names[0] == test.Name);
        foreach (string name in names)
        {
            Require(context.Runtime.Modules.IsModuleLoaded(name));
            Require(context.Runtime.WhereIs(name) is Atom { Name: Undefined });
        }
        Term result = await test.Invoke(context);
        foreach (string name in names)
            Require(context.Runtime.WhereIs(name) is Atom { Name: Undefined });

        return result;
    }

    private static async ValueTask<Term> Configuration(ProcessContext context, LinkedCase test)
    {
        Require(test.Name is AdminModule or ManagerCheckNames.SslDistribution or LibraryCheckNames.InetsSupervisor);
        string app = test.Name == LibraryCheckNames.InetsSupervisor ? LibraryCheckNames.Inets : Ssl;
        var values = test.Fixture ?? throw Invalid();
        var descriptor = Tuple(A(Application), A(app), List(Tuple(A(Env), values)));
        Require(await Call(
            context,
            Application,
            Load,
            descriptor
        ) is Atom { Name: Ok });
        try
        {
            return await test.Invoke(context);
        }
        finally
        {
            Require(await Call(
                context,
                Application,
                Unload,
                A(app)
            ) is Atom { Name: Ok });
        }
    }

    private static async ValueTask<Term> DebuggerTable(ProcessContext context, LinkedCase test)
    {
        Require(test.Probe.Module == DebuggerModule && test.Name == DebuggerTableName);
        var table = A(test.Name);
        var options = List(A(ControlCheckNames.Named), A(Public), A(Set));
        Require(table.Equals(await Call(
            context,
            ControlCheckNames.Ets,
            ControlCheckNames.New,
            table,
            options
        )));
        try
        {
            Require(await Call(
                context,
                ControlCheckNames.Ets,
                ControlCheckNames.Insert,
                table,
                Tuple(A(Key), A(DirectCheckNames.Value))
            ) is Atom { Name: ErlangBooleanAtoms.True });
            Term value = await test.Invoke(context);
            var rows = await Call(
                context,
                ControlCheckNames.Ets,
                TableList,
                table
            );

            return Tuple(value, await Call(
                context,
                DirectCheckNames.Lists,
                Sort,
                rows
            ));
        }
        finally
        {
            Require(await Call(
                context,
                ControlCheckNames.Ets,
                ControlCheckNames.Delete,
                table
            )
                is Atom { Name: ErlangBooleanAtoms.True });
        }
    }

    private static async ValueTask<Term> Session(ProcessContext context, LinkedCase test)
    {
        Require(test.Name == CacheModule);
        var args = test.Probe.Arguments.ToArray();
        Term table = test.Probe.Function == Init
            ? await test.Invoke(context)
            : await Call(
                context,
                CacheModule,
                Init,
                List(Tuple(A(Role), A(Client)))
            );

        ValueTask<Term> Attribute(string key) => Call(
            context,
            ControlCheckNames.Ets,
            Info,
            table,
            A(key)
        );
        try
        {
            Require(context.Self.Equals(await Attribute(Owner)));
            Term value;
            if (test.Probe.Function == Init)
            {
                value = Tuple(await Attribute(Name), await Attribute(ServerCheckNames.Type), await Attribute(Protection));
            }
            else
            {
                foreach (var seed in Cons.Items(test.Fixture ?? throw Invalid()))
                {
                    if (seed is not TupleTerm { Items: [var key, var data] })
                        throw Invalid(seed);
                    Require(await Call(
                        context,
                        CacheModule,
                        Update,
                        table,
                        key,
                        data
                    )
                        is Atom { Name: ErlangBooleanAtoms.True });
                }
                for (int i = 0; i < args.Length; ++i)
                {
                    args[i] = args[i] switch
                    {
                        Atom { Name: TableToken } => table,
                        Atom { Name: Append } => await Call(
                            context,
                            DirectCheckNames.ErlangModule,
                            MakeFun,
                            A(DirectCheckNames.ErlangModule),
                            A(Append),
                            I(2)
                        ),
                        _ => args[i]
                    };
                }
                value = await test.Invoke(context, args);
            }
            Term after = test.Probe.Function == Terminate
                ? await Call(
                    context,
                    ControlCheckNames.Ets,
                    Info,
                    table
                )
                : await Call(
                    context,
                    ControlCheckNames.Ets,
                    TableList,
                    table
                );

            return Tuple(value, after);
        }
        finally
        {
            if (await Call(
                context,
                ControlCheckNames.Ets,
                Info,
                table
            ) is not Atom { Name: Undefined })
                Require(await Call(
                    context,
                    ControlCheckNames.Ets,
                    ControlCheckNames.Delete,
                    table
                )
                    is Atom { Name: ErlangBooleanAtoms.True });
        }
    }
}
