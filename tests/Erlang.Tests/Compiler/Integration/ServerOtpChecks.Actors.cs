using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ServerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ServerOtpChecks
{
    private static async Task NodeCounts(ProcessContext context)
    {
        ValueTask<Term> Change(Term flag) => Call(
            context,
            Network,
            ChangeFlag,
            flag
        );
        Require((await Change(A(True))).Equals(A(G.Ok)));
        Require((await Change(A(True))).Equals(A(G.Ok)));
        Require((await Change(I(1))).Equals(A(G.Error)));
        await using var other = new RuntimeNodeFoundationHostActor(context.Runtime);
        var remote = await other.InvokeAsync(async actor =>
            await Call(
                actor,
                G.ErlangModule,
                ErlangModuleNames.ProcessFlag,
                A(ChangeFlag),
                A(False)
            ));
        Require(remote.Equals(I(0)));
        Require((await Call(
            context,
            G.ErlangModule,
            ErlangModuleNames.ProcessFlag,
            A(ChangeFlag),
            A(True)
        )).Equals(I(2)));
        Require((await Change(A(False))).Equals(A(G.Ok)));
        Require((await Call(
            context,
            G.ErlangModule,
            ErlangModuleNames.ProcessFlag,
            A(ChangeFlag),
            A(False)
        )).Equals(I(0)));
    }

    private static async Task DebuggerTable(ProcessContext context)
    {
        Term startup = await Call(context, Rpc, C.Start);
        if (startup is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid rex] } || !rex.Equals(context.Runtime.WhereIs(Rex)))
            throw new InvalidOperationException(Failure);
        try
        {
            var name = A(Table);
            Term table = await Call(
                context,
                C.Ets,
                C.New,
                name,
                List(A(C.Named), A(Public))
            );
            Require(name.Equals(table));
            var db = Tuple(context.Runtime.NodeAtom, name);
            Require((await Call(
                context,
                M.Name_dbg_idb,
                C.Insert,
                db,
                I(1),
                A(G.Mark)
            )).Equals(A(True)));
            Require((await Call(
                context,
                M.Name_dbg_idb,
                V.Lookup,
                table,
                I(1)
            )).Equals(Tuple(A(G.Ok), A(G.Mark))));
            Require((await Call(
                context,
                M.Name_dbg_idb,
                V.Lookup,
                db,
                I(1)
            )).Equals(Tuple(A(G.Ok), A(G.Mark))));
            var state = await Call(
                context,
                Sys,
                GetState,
                rex
            );
            if (state is not MapTerm map || !map.TryGet(A(Observer), out var entry)
                || entry is not TupleTerm { Items: [Pid observer, ReferenceTerm] })
                throw new InvalidOperationException(Failure);
            using var deadline = new CancellationTokenSource(G.Deadline);
            Term owned;
            do
            {
                deadline.Token.ThrowIfCancellationRequested();
                owned = await Call(
                    context,
                    Persistent,
                    Get,
                    A(RpcObserverTable),
                    A(Undefined)
                );
                if (owned is Atom { Name: Undefined })
                    await Task.Yield();
            } while (owned is Atom { Name: Undefined });
            Require((await Call(
                context,
                C.Ets,
                Info,
                owned,
                A(Owner)
            )).Equals(observer));
            Require(context.Runtime.IsAlive(observer));
        }
        finally
        {
            Require((await Call(context, Rpc, G.Stop)).Equals(A(Stopped)));
        }
    }

    private static async Task HandlerDown(ProcessContext context)
    {
        const string watcher = M.Name_logger_handler_watcher;
        Term startup = await Call(context, watcher, S.Start);
        if (startup is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid manager] })
            throw new InvalidOperationException(Failure);
        try
        {
            var child = new RuntimeNodeFoundationHostActor(context.Runtime);
            await using (child)
            {
                var actor = await child.Ready.WaitAsync(G.Deadline);
                Require((await Call(
                    context,
                    watcher,
                    RegisterHandler,
                    A(Handler),
                    actor.Self
                )).Equals(A(G.Ok)));
                Term registered = await Call(
                    context,
                    Sys,
                    GetState,
                    manager
                );
                Require(registered is TupleTerm
                {
                    Items: [Atom { Name: State }, Cons
                    {
                        Head: TupleTerm { Items: [Atom { Name: Handler }, ReferenceTerm] }, Tail: Nil
                    }]
                });
            }
            using var deadline = new CancellationTokenSource(G.Deadline);
            while (!(await Call(
                context,
                Sys,
                GetState,
                manager
            )).Equals(Tuple(A(State), Nil.Value)))
            {
                deadline.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }
        finally
        {
            Require((await Call(
                context,
                G.GenServer,
                G.Stop,
                manager
            )).Equals(A(G.Ok)));
        }
    }

    private static async Task RemoteFilter(ProcessContext context)
    {
        static Term Event(string key, Term value) => new MapTerm(new Dictionary<Term, Term>
        {
            [A(Meta)] = new MapTerm(new Dictionary<Term, Term> { [A(key)] = value })
        });
        const string module = M.Name_logger_filters;
        var local = Event(Leader, context.Self);
        var peer = Event(Leader, new Pid(Remote, 7, 2));
        Require((await Call(
            context,
            module,
            RemoteGroup,
            local,
            A(Log)
        )).Equals(A(Ignore)));
        Require((await Call(
            context,
            module,
            RemoteGroup,
            peer,
            A(Log)
        )).Equals(peer));
        Require((await Call(
            context,
            module,
            RemoteGroup,
            peer,
            A(G.Stop)
        )).Equals(A(G.Stop)));
        var app = Event(Domain, List(A(OtpDomain), A(Sasl)));
        Require((await Call(
            context,
            module,
            Domain,
            app,
            Tuple(A(Log), A(Sub), List(A(OtpDomain)))
        )).Equals(app));
    }

    private static async Task SessionManager(ProcessContext context)
    {
        Require(LocalApplicationHost.Attach(context.Runtime) is not null);
        var backend = Tuple(A(Session), A(M.Name_ssl_client_session_cache_db));
        var init = Tuple(A(SessionArgs), List(A(G.Mark)));
        var expiry = Tuple(A(Lifetime), I(60));
        var app = Tuple(A(Application), A(Ssl), List(Tuple(A(Env), List(backend, init, expiry))));
        Require((await Call(
            context,
            Application,
            Load,
            app
        )).Equals(A(G.Ok)));
        try
        {
            var args = await Call(context, M.Name_ssl_admin_sup, Options);
            Require(args.Equals(List(expiry, backend, init)));
            var cache = await Call(
                context,
                M.Name_ssl_client_session_cache_db,
                S.Init,
                init.Items[1]
            );
            Require((await Call(
                context,
                M.Name_ssl_client_session_cache_db,
                V.Size,
                cache
            )).Equals(I(0)));
            Require((await Call(
                context,
                M.Name_ssl_client_session_cache_db,
                Terminate,
                cache
            )).Equals(A(True)));
        }
        finally
        {
            Require((await Call(
                context,
                Application,
                Unload,
                A(Ssl)
            )).Equals(A(G.Ok)));
        }
        Require(await Call(context, M.Name_ssl_admin_sup, Options) is Nil);
    }

    private static async Task Children(ProcessContext context)
    {
        const string parent = M.Name_megaco_sup;
        const string trans = M.Name_megaco_trans_sup;
        var top = await Call(
            context,
            S.Supervisor,
            S.Start,
            Tuple(A(G.Local), A(parent)),
            A(M.Name_megaco_misc_sup),
            Nil.Value
        );
        if (top is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid pid] })
            throw new InvalidOperationException(Failure);
        try
        {
            Term created = await Call(
                context,
                parent,
                StartSupervisor,
                A(trans)
            );
            if (created is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid child] } || !child.Equals(context.Runtime.WhereIs(trans)))
                throw new InvalidOperationException(Failure);
            Require(await Call(
                context,
                S.Supervisor,
                S.Children,
                child
            ) is Nil);
            Require((await Call(
                context,
                parent,
                StopSupervisor,
                A(trans)
            )).Equals(A(G.Ok)));
            Require(!context.Runtime.IsAlive(child) && await Call(
                context,
                S.Supervisor,
                S.Children,
                pid
            ) is Nil);

            var accept = A(M.Name_megaco_tcp_accept_sup);
            var spec = Tuple(
                accept,
                Tuple(accept, A(S.Start), Nil.Value),
                A(Temporary),
                I(1000),
                A(S.Supervisor),
                List(accept)
            );
            var result = await Call(
                context,
                S.Supervisor,
                StartChild,
                pid,
                spec
            );
            if (result is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid worker] })
                throw new InvalidOperationException(Failure);
            Require((await Call(
                context,
                M.Name_megaco_tcp_sup,
                WhichAccept,
                pid
            )).Equals(Tuple(A(G.Ok), worker)));
            Require(await Call(
                context,
                S.Supervisor,
                S.Children,
                worker
            ) is Nil);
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

    private static async Task MissingWorker(ProcessContext context)
    {
        const string module = M.Name_megaco_sup;
        Term missing = A(MissingConfig);
        Term frames = new Cons(
            Tuple(
                missing,
                A(S.Start),
                Nil.Value,
                Nil.Value
            ),
            Cons.From(StartupFrames.Select(row => Frame(
                row.Module,
                row.Function,
                I(row.Arity),
                row.File,
                row.Line
            )))
        );
        Term failure = Tuple(A(ExitTag), Tuple(A(V.Undef), frames));
        var expected = Tuple(A(G.Error), Tuple(A(Shutdown), Tuple(A(StartFailed), missing, failure)));
        var result = await Call(context, module, C.Start);
        Require(result.Equals(expected));
        foreach (string name in new[] { module, M.Name_megaco_misc_sup, M.Name_megaco_trans_sup })
            Require(context.Runtime.WhereIs(name) is Atom { Name: Undefined });
    }
}
