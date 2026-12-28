// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using API = Erlang.ApplicationApi;
using E = Erlang.RuntimeEtsFacetNames;
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ApplicationEnvironmentController
{
    private async ValueTask<Term> Terminate(Term reason, Term current)
    {
        ValueTask<Term> Read(string key) => Call(
            ApplicationModule.Name,
            API.GetEnv,
            A(P.Kernel),
            A(key)
        );

        if (await Read(N.ShutdownFunction) is TupleTerm { Items: [Atom { Name: P.Ok }, TupleTerm { Items: [var module, var function] }] })
        {
            try
            {
                _ = await Runtime(
                    N.Apply,
                    module,
                    function,
                    Term.List(reason)
                );
            }
            catch (ErlangException)
            {
                // terminate/2 deliberately catches failures from shutdown_func.
            }
        }
        var timeout = await Read(N.ShutdownTimeout) switch
        {
            Atom { Name: P.Undefined } => Infinity,
            TupleTerm { Items: [Atom { Name: P.Ok }, var value] } => value,
            var other => throw Choice(other)
        };
        foreach (var running in Cons.Items(ApplicationEnvironmentState.Read(current).Running))
            if (running is TupleTerm { Items: [_, Pid pid] }) await StopMaster(pid, timeout);

        var deleted = await Table(E.Delete);
        if (!IsTrue(deleted)) throw new ErlangException(T(A(ErlangErrorReasons.BadMatch), deleted));

        return Ok;
    }

    private async ValueTask StopMaster(Pid pid, Term timeout)
    {
        var monitor = await Runtime(N.Monitor, A(N.Process), pid);
        _ = await Runtime(N.Unlink, pid);
        _ = await Runtime(N.Exit, pid, A(P.Shutdown));
        var linked = await context.ReceiveErlangAsync(
            item => item is TupleTerm { Items: [Atom { Name: P.ExitSignal }, var from, _] } && from.Equals(pid) ? item : null,
            I(0)
        );
        if (linked != null) return;

        bool IsDown(Term item)
            => item is TupleTerm { Items: [Atom { Name: N.Down }, var id, Atom { Name: N.Process }, var sender, _] }
                && monitor.Equals(id) && pid.Equals(sender);

        while (true)
        {
            var received = await context.ReceiveErlangAsync(
                item => IsDown(item) || item is TupleTerm { Items: [Atom { Name: N.GenCall }, _, _] } ? item : null,
                timeout
            );
            if (received == null)
            {
                _ = await Runtime(N.Exit, pid, A(N.Kill));
                _ = await context.ReceiveErlangAsync(item => IsDown(item) ? item : null, Infinity);

                return;
            }
            if (received is not TupleTerm { Items: [Atom { Name: N.GenCall }, var from, _] }) return;
            _ = await Call(
                P.GenServer,
                P.Reply,
                from,
                Error(A(N.Terminating))
            );
        }
    }
}
