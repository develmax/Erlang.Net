// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed record ApplicationEnvironmentState(
    Term Loading,
    Term Starting,
    Term StartFalse,
    Term Running,
    Term Control,
    Term Started,
    Term StartRequests,
    Term StopRequests,
    Term Configuration
)
{
    internal static ApplicationEnvironmentState Empty => new(
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value,
        Nil.Value
    );

    internal static ApplicationEnvironmentState Read(Term state)
    {
        if (state is not TupleTerm
            {
                Items: [Atom { Name: N.State }, var loading, var starting, var startFalse,
                var running, var control, var started, var startRequests, var stopRequests, var config]
            })
            throw new ErlangException(Term.Tuple(A(N.BadRecord), state));

        return new(
            loading,
            starting,
            startFalse,
            running,
            control,
            started,
            startRequests,
            stopRequests,
            config
        );
    }

    internal TupleTerm ToRecord() => Term.Tuple(
        A(N.State),
        Loading,
        Starting,
        StartFalse,
        Running,
        Control,
        Started,
        StartRequests,
        StopRequests,
        Configuration
    );

    internal Term Info(Term loaded) => Term.List(
        Term.Tuple(A(N.Loaded), loaded),
        Term.Tuple(A(N.Loading), Loading),
        Term.Tuple(A(N.Started), Started),
        Term.Tuple(A(N.StartFalse), StartFalse),
        Term.Tuple(A(P.Running), Running),
        Term.Tuple(A(N.Starting), Starting)
    );
}
