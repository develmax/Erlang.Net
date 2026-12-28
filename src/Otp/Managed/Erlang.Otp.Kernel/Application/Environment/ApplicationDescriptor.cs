// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

// Keep the two record layouts visible to OTP modules and direct ETS readers.
// The environment lives in separate rows and has to be read on each query.
internal sealed record ApplicationDescriptor(
    Term Name,
    Term Description,
    Term Id,
    Term Version,
    Term Modules,
    Term MaxP,
    Term MaxT,
    Term Registered,
    Term Included,
    Term Optional,
    Term Applications,
    Term Module,
    Term Phases
)
{
    internal TupleTerm ToRecord() => Term.Tuple(
        A(N.Appl),
        Name,
        Term.Tuple(
            A(N.Data),
            Name,
            Registered,
            Phases,
            Module,
            Modules,
            MaxP,
            MaxT
        ),
        Description,
        Id,
        Version,
        Included,
        Optional,
        Applications
    );

    internal static ApplicationDescriptor Read(Term value)
    {
        if (value is not TupleTerm
            {
                Items: [Atom { Name: N.Appl }, var name, var data, var description,
                var id, var version, var included, var optional, var applications]
            })
            throw BadRecord(value);
        if (data is not TupleTerm
            {
                Items: [Atom { Name: N.Data }, _, var registered, var phases,
                var module, var modules, var maxP, var maxT]
            })
            throw BadRecord(data);

        return new(
            name,
            description,
            id,
            version,
            modules,
            maxP,
            maxT,
            registered,
            included,
            optional,
            applications,
            module,
            phases
        );
    }

    internal Term Keys(Term environment) => Term.List(
        Term.Tuple(A(N.Description), Description),
        Term.Tuple(A(N.Id), Id),
        Term.Tuple(A(N.Version), Version),
        Term.Tuple(A(N.Modules), Modules),
        Term.Tuple(A(N.MaxP), MaxP),
        Term.Tuple(A(N.MaxT), MaxT),
        Term.Tuple(A(N.Registered), Registered),
        Term.Tuple(A(N.Included), Included),
        Term.Tuple(A(P.OptionalApplications), Optional),
        Term.Tuple(A(P.Applications), Applications),
        Term.Tuple(A(P.Env), environment),
        Term.Tuple(A(P.Mod), Module),
        Term.Tuple(A(N.Phases), Phases)
    );

    private static ErlangException BadRecord(Term value)
        => new(Term.Tuple(A(N.BadRecord), value));

    internal static TupleTerm LoadedPattern()
    {
        var any = A(N.Any);

        return Term.Tuple(
            A(N.Appl),
            any,
            any,
            A(N.Second),
            any,
            A(N.Third),
            any,
            any,
            any
        );
    }

    internal static Term? KeyPattern(string key, string capture)
    {
        var any = A(N.Any);

        Atom Field(string name) => key == name ? A(capture) : any;

        Term data = key switch
        {
            N.Registered or N.Phases or P.Mod or N.Modules or N.MaxP or N.MaxT => Term.Tuple(
                A(N.Data),
                any,
                Field(N.Registered),
                Field(N.Phases),
                Field(P.Mod),
                Field(N.Modules),
                Field(N.MaxP),
                Field(N.MaxT)
            ),
            N.Description or N.Id or N.Version or N.Included or P.OptionalApplications or P.Applications => any,
            _ => Nil.Value
        };
        if (data is Nil) return null;

        return Term.Tuple(
            A(N.Appl),
            any,
            data,
            Field(N.Description),
            Field(N.Id),
            Field(N.Version),
            Field(N.Included),
            Field(P.OptionalApplications),
            Field(P.Applications)
        );
    }
}
