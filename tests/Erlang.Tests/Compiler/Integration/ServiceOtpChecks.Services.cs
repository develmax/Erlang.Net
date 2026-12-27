using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using G = Erlang.Tests.GenContractNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ServiceOtpChecks
{
    private static async Task Configure(ProcessContext context)
    {
        const string config = M.Name_logger_config;
        var table = await Call(
            context,
            config,
            C.New,
            A(Table)
        );
        try
        {
            var threshold = new MapTerm(new Dictionary<Term, Term> { [A(Level)] = A(Emergency) });
            Require((await Call(
                context,
                config,
                Set,
                table,
                A(Primary),
                threshold
            )).Equals(A(G.Ok)));
        }
        finally
        {
            Require((await Call(
                context,
                C.Ets,
                C.Delete,
                table
            )).Equals(A(True)));
        }
    }

    private static async Task Overrides(ProcessContext context)
    {
        const string config = M.Name_logger_config;
        var name = A(G.Mark);
        Require((await Call(
            context,
            config,
            Allow,
            A(Notice),
            name
        )).Equals(A(False)));
        Require((await Call(
            context,
            config,
            SetLevel,
            List(name),
            A(Notice)
        )).Equals(A(G.Ok)));
        Require((await Call(
            context,
            config,
            Allow,
            A(Notice),
            name
        )).Equals(A(True)));
        Require((await Call(context, config, GetLevel)).Equals(List(Tuple(name, A(Notice)))));
        Require((await Call(
            context,
            config,
            UnsetLevel,
            A(All)
        )).Equals(A(G.Ok)));
        Require((await Call(
            context,
            config,
            Allow,
            A(Notice),
            name
        )).Equals(A(False)));
        Require(await Call(context, config, GetLevel) is Nil);
    }

    private static void CheckMissing(Term trace, Term arguments)
    {
        Require(trace is Cons { Head: TupleTerm { Items: [Atom { Name: M.Name_logger_config }, Atom { Name: Allow }, var values, Nil] } }
            && arguments.Equals(values));
    }

    private static async Task WithoutConfig(ProcessContext context)
    {
        var alarm = Tuple(A(G.Mark), I(1));
        try
        {
            await Call(
                context,
                M.Name_alarm_handler,
                HandleEvent,
                Tuple(A(SetAlarm), alarm),
                Nil.Value
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(A(Undef)));
            CheckMissing(error.StackTraceTerm, List(A(Notice)));
        }
    }

    private static ValueTask<Term> StartInvalid(ProcessContext context) =>
        Call(
            context,
            M.Name_megaco_misc_sup,
            C.Start,
            A(C.Normal),
            Nil.Value
        );

    private static async Task WithoutReporter(ProcessContext context)
    {
        var result = await StartInvalid(context);
        if (result is not TupleTerm { Items: [Atom { Name: G.Error }, TupleTerm { Items: [Atom { Name: Undef }, var trace] }] })
            throw new InvalidOperationException(Failure);
        CheckMissing(trace, List(A(G.Error), A(G.ProcLib)));
    }

    private static async Task InitFailure(ProcessContext context)
    {
        var failed = Tuple(A(G.Error), Tuple(A(ErlangErrorReasons.BadArgument), List(Nil.Value)));
        var returned = Tuple(A(M.Name_megaco_misc_sup), A(G.Init), failed);
        var expected = Tuple(A(G.Error), Tuple(A(BadReturn), returned));
        Require((await StartInvalid(context)).Equals(expected));
    }

    private static Pid Started(Term result) =>
        result is TupleTerm { Items: [Atom { Name: G.Ok }, Pid child] }
            ? child : throw new InvalidOperationException(Failure);

    private static async Task EventManager(ProcessContext context)
    {
        const string service = M.Name_alarm_handler;
        Pid pid = Started(await Call(context, service, S.Start));
        try
        {
            Require(context.Runtime.WhereIs(service).Equals(pid));
            var alarm = Tuple(A(G.Mark), I(1));
            Require((await Call(
                context,
                service,
                SetAlarm,
                alarm
            )).Equals(A(G.Ok)));
            Require((await Call(context, service, GetAlarms)).Equals(List(alarm)));
            Require((await Call(
                context,
                service,
                ClearAlarm,
                A(G.Mark)
            )).Equals(A(G.Ok)));
            Require(await Call(context, service, GetAlarms) is Nil);
            Require((await Call(
                context,
                service,
                AddHandler,
                A(CommonTest)
            )).Equals(A(G.Ok)));
            Require((await Call(
                context,
                GenEvent,
                Handlers,
                pid
            )).Equals(List(A(CommonTest), A(service))));
        }
        finally
        {
            Require((await Call(
                context,
                GenEvent,
                G.Stop,
                pid
            )).Equals(A(G.Ok)));
        }
    }

    private static async Task Children(ProcessContext context)
    {
        const string module = M.Name_mnesia_ext_sup;
        Pid pid = Started(await Call(context, module, C.Start));
        try
        {
            var name = A(G.Mark);
            Term[] arguments = [name, A(GenEvent), A(S.Start), Nil.Value];
            Pid worker = Started(await Call(
                context,
                module,
                StartProc,
                arguments
            ));
            Require(context.Runtime.IsAlive(worker));
            Require((await Call(
                context,
                module,
                StopProc,
                name
            )).Equals(A(G.Ok)));
            Require(!context.Runtime.IsAlive(worker));
            Pid next = Started(await Call(
                context,
                module,
                StartProc,
                arguments
            ));
            Require(!worker.Equals(next) && context.Runtime.IsAlive(next));
            Require((await Call(
                context,
                module,
                StopProc,
                name
            )).Equals(A(G.Ok)));
            Require(!context.Runtime.IsAlive(next));
        }
        finally
        {
            Require((await Call(
                context,
                S.Supervisor,
                G.Stop,
                pid
            )).Equals(A(G.Ok)));
        }
    }
}
