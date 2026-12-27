using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using D = Erlang.Tests.DirectOtpTestNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ManagerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ManagerOtpChecks
{
    private static async Task StopChecked(ProcessContext context, string name, Term result)
    {
        if (result is not TupleTerm { Items: [Atom { Name: G.Ok }, Pid owner] })
            throw new InvalidOperationException(Failure);
        Require(context.Runtime.WhereIs(name).Equals(owner));
        Require(context.Runtime.IsAlive(owner));
        Require((await Call(
            context,
            S.Supervisor,
            S.Children,
            owner
        )).Equals(Nil.Value));
        Require((await Call(
            context,
            S.Supervisor,
            S.Stop,
            owner
        )).Equals(A(G.Ok)));
        Require(!context.Runtime.IsAlive(owner));
        Require(context.Runtime.WhereIs(name).Equals(A(ServerOtpTestNames.Undefined)));
    }

    private static async Task Checkpoint(ProcessContext context)
    {
        var result = await Call(
            context,
            M.Name_mnesia_checkpoint_sup,
            G.Init,
            Nil.Value
        );
        if (result is not TupleTerm { Items: [Atom { Name: G.Ok }, TupleTerm { Items: [TupleTerm flags, var children] }] })
            throw new InvalidOperationException(Failure);
        var child = (TupleTerm)Cons.Items(children).Single();
        Require(flags.Items[2].Equals(I(86400000)));
        Require(child.Items[3].Equals(I(3000)));
        Require(child.Items[0].Equals(A(M.Name_mnesia_checkpoint_sup)));
        var started = await Call(context, M.Name_mnesia_checkpoint_sup, Start);
        await StopChecked(context, M.Name_mnesia_checkpoint_sup, started);
    }

    private static async Task WorkerSpecs(ProcessContext context)
    {
        var result = await Call(
            context,
            M.Name_diameter_misc_sup,
            G.Init,
            Nil.Value
        );
        if (result is not TupleTerm { Items: [Atom { Name: G.Ok }, TupleTerm { Items: [_, var children] }] })
            throw new InvalidOperationException(Failure);
        var specs = Cons.Items(children).Cast<TupleTerm>().ToArray();
        Require(specs.Length == Workers.Length);
        for (int i = 0; i < Workers.Length; i++)
        {
            var worker = A(Workers[i]);
            Require(specs[i].Items[0].Equals(worker));
            Require(specs[i].Items[1].Equals(Tuple(worker, A(S.Start), Nil.Value)));
            Require(specs[i].Items[3].Equals(I(1000)));
            Require(specs[i].Items[5].Equals(List(worker)));
        }
    }

    private static async Task Application(ProcessContext context)
    {
        Require(LocalApplicationHost.Attach(context.Runtime) is not null);
        var started = await Call(
            context,
            M.Name_tftp_app,
            Start,
            A(Normal),
            Nil.Value
        );
        await StopChecked(context, M.Name_tftp_sup, started);
        Require((await Call(
            context,
            M.Name_tftp_app,
            G.Stop,
            A(Normal)
        )).Equals(A(G.Ok)));
    }

    private static async Task Options(ProcessContext context)
    {
        Require(LocalApplicationHost.Attach(context.Runtime) is not null);
        var result = await Call(
            context,
            M.Name_ssl_dist_admin_sup,
            G.Init,
            Nil.Value
        );
        if (result is not TupleTerm { Items: [Atom { Name: G.Ok }, TupleTerm { Items: [_, var children] }] })
            throw new InvalidOperationException(Failure);
        var specs = Cons.Items(children).Cast<MapTerm>().ToArray();
        Require(specs.Length == 2);
        Require(specs[1].TryGet(A(Id), out var id) && A(ManagerId).Equals(id));
        Require(specs[1].TryGet(A(Start), out var call) && call is TupleTerm { Items: [_, _, var args] }
            && args.Equals(List(Nil.Value)));
    }

    private static async Task Notifications(ProcessContext context)
    {
        Term logger = await Call(
            context,
            M.Name_logger_config,
            C.New,
            A(V.Logger)
        );
        var threshold = new MapTerm(new Dictionary<Term, Term> { [A(V.Level)] = A(V.Emergency) });
        Require((await Call(
            context,
            M.Name_logger_config,
            V.Set,
            logger,
            A(V.Primary),
            threshold
        )).Equals(A(G.Ok)));

        ValueTask<Term> Notify(string function) => Call(
            context,
            M.Name_snmpm_user_default,
            function,
            A(S.Invalid),
            I(42),
            Nil.Value
        );
        Require((await Notify(HandleInform)).Equals(A(NoReply)));
        Require((await Notify(HandleReport)).Equals(A(Ignore)));
    }
}
