// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using L = Erlang.ListModuleNames;
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ApplicationEnvironmentController
{
    private static bool IsList(Term value) => value is Cons or Nil;

    private ValueTask<Term> Text(string format, Term value)
        => Call(
            IoLibraryDependencies.Formatter,
            N.Format,
            Term.String(format),
            Term.List(value)
        );

    private async ValueTask<Term> Describe(Term reason)
    {
        if (ApplicationEnvironmentText.Printable(reason, context.Runtime.PrintableRange))
            return reason;

        return await Lists(L.Flatten, await Text(N.Compact, reason));
    }

    private async ValueTask<Term> Invalid(params Term[] parts)
        => Error(await Lists(L.Flatten, Term.List(parts)));

    private async ValueTask<Term> CheckConfiguration(Term config)
    {
        while (config is Cons cell)
        {
            if (cell.Head is not TupleTerm { Items: [var name, var parameters] })
                return await Invalid(Term.String(N.InvalidEntry), await Text(N.Pretty, cell.Head));
            if (name is not Atom || !IsList(parameters))
                return await Invalid(
                    Term.String(N.AppPrefix),
                    await Text(N.Pretty, name),
                    Term.String(IsList(parameters) ? N.BadName : N.BadParams)
                );
            if (IsTrue(await Lists(
                L.KeyMember,
                name,
                I(1),
                cell.Tail
            )))
                return await Invalid(Term.String(N.Duplicate), await Runtime(N.AtomToList, name));

            var result = await CheckParameters(parameters, name);
            if (!result.Equals(Ok)) return result;
            config = cell.Tail;
        }

        return config is Nil ? Ok : Error(Term.String(N.InvalidConfig));
    }

    private async ValueTask<Term> CheckParameters(Term parameters, Term name)
    {
        async ValueTask<Term> BadParameter(string problem, Term detail) => await Invalid(
            Term.String(N.AppPrefix),
            await Runtime(N.AtomToList, name),
            Term.String(problem),
            detail
        );

        while (parameters is Cons cell)
        {
            if (cell.Head is not TupleTerm { Items: [var key, var value] })
                return await BadParameter(N.InvalidParam, await Text(N.Pretty, cell.Head));
            if (key is not Atom)
                return await BadParameter(N.InvalidParamName, await Text(N.Pretty, key));
            if (IsTrue(await Lists(
                L.KeyMember,
                key,
                I(1),
                cell.Tail
            )))
                return await BadParameter(N.DuplicateParam, await Runtime(N.AtomToList, key));
            if (name is Atom { Name: P.Kernel } && key is Atom { Name: N.Distributed } && !Distributed(value))
                return Error(Term.String(N.InvalidDistribution));
            parameters = cell.Tail;
        }
        if (parameters is not Nil) throw Clause();

        return Ok;
    }

    private static bool Distributed(Term entries)
    {
        while (entries is Cons cell)
        {
            if (cell.Head is not TupleTerm { Items: [Atom, Nil or Cons] or [Atom, Integer or Atom { Name: P.Infinity }, Nil or Cons] })
                return false;
            entries = cell.Tail;
        }

        return entries is Nil;
    }
}
