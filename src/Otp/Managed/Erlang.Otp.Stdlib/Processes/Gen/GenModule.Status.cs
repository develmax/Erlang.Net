// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule
{
    private async ValueTask<Term> Option(string key, Term options, Term fallback)
    {
        var (function, arity, line) = key switch
        {
            TimeoutAtom => (TimeoutAtom, 1, GenLines.LookupTimeout),
            SpawnOpt => (SpawnOpts, 1, GenLines.LookupSpawn),
            _ => (HibernateAfter, 1, GenLines.LookupHibernate)
        };
        Term result;
        using (Site(function, arity, line))
        {
            result = await InvokeModule(
                Lists,
                Keyfind,
                A(key),
                Term.I(1),
                options
            );
        }

        return result switch
        {
            Atom { Name: False } => fallback,
            TupleTerm { Items: [_, var value] } => value,
            _ => throw Unexpected(
                function,
                arity,
                line,
                result
            )
        };
    }

    private async ValueTask<Term> DebugFlags(Term name, Term options)
    {
        // An explicitly supplied empty list still calls the selected sys module.
        Term entry;
        using (Site(DebugOptions, 2, GenLines.LookupDebug))
        {
            entry = await InvokeModule(
                Lists,
                Keyfind,
                A(Debug),
                Term.I(1),
                options
            );
        }
        if (Is(entry, False))
            return Nil.Value;
        if (entry is not TupleTerm { Items: [_, var flags] })
            throw Unexpected(
                DebugOptions,
                2,
                GenLines.LookupDebug,
                entry
            );
        try
        {
            return await InvokeModule(Sys, DebugOptions, flags);
        }
        catch (ErlangException)
        {
            await InvokeModule(
                ErrorLogger,
                Format,
                Term.String(BadOptions),
                Term.List(name, flags)
            );

            return Nil.Value;
        }
    }

    private async ValueTask<Term> StatusHeader(Term title, Term name)
    {
        if (name is not (Pid or Atom))
            return Term.Tuple(title, name);
        var label = name is Pid ? await Bif(PidToList, name) : name;

        return await InvokeModule(Lists, Concat, Term.List(title, Term.String(Gap), label));
    }

    private async ValueTask<Term> StatusMap(Term[] args)
    {
        var module = args[0];
        var status = args[2];
        var modern = await Bif(
            FunctionExported,
            module,
            A(FormatStatus),
            Term.I(1)
        );
        var legacy = await Bif(
            FunctionExported,
            module,
            A(FormatStatus),
            Term.I(2)
        );
        if (Is(modern, True))
        {
            Term result;
            try
            {
                result = await DynamicCall(module, FormatStatus, status);
            }
            catch (ErlangException)
            {
                return await StatusFailure(module, status, Crashed);
            }
            if (result is not MapTerm updated)
                return await StatusFailure(module, status, NotMap);
            var merged = (MapTerm)await InvokeModule(
                Maps,
                Merge,
                status,
                updated
            );

            // gen.erl compares the merged size to the callback result's size.
            return merged.Entries.Count == updated.Entries.Count
                ? merged
                : await StatusFailure(module, status, UnknownKeys);
        }
        if (!Is(legacy, True) || args[3] is not (Cons or Nil))
            return status;
        Term value;
        try
        {
            value = await DynamicCall(
                module,
                FormatStatus,
                args[1],
                args[3]
            );
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            value = error.Reason;
        }
        catch (ErlangException)
        {
            return await StatusFailure(module, status, CrashedLegacy);
        }

        return await InvokeModule(
            Maps,
            Put,
            A(Status),
            value,
            status
        );
    }

    private ValueTask<Term> StatusFailure(Term module, Term status, string suffix)
        => InvokeModule(
            Maps,
            Put,
            A(Exit),
            Term.String(((Atom)module).Name + suffix),
            status
        );
}
