// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Collections.Concurrent;

namespace Erlang;

internal readonly struct CalendarSource(ProcessContext context)
{
    private static readonly ConcurrentDictionary<int, Term> locations = new();
    private static readonly Term file = Term.Tuple(
        Term.A(ErlangSourceLocationNames.File),
        Term.String(CalendarNames.Source)
    );

    private static Term Location(int line) => locations.GetOrAdd(
        line,
        static value => Term.List(file, Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(value)))
    );

    internal IDisposable At(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            CalendarLibraryNames.Module,
            function,
            arity,
            Location(line),
            new object()
        );

    internal ErlangException Clause(string function, int line, params Term[] arguments)
        => RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.FunctionClause),
            context.CaptureExecutionChain(),
            CalendarLibraryNames.Module,
            function,
            arguments,
            false,
            Location(line)
        );

    internal ErlangException Error(
        string function,
        int arity,
        int line,
        Term reason
    )
    {
        using var frame = At(function, arity, line);

        return context.CaptureSourceFailure(new ErlangException(reason));
    }

    internal Term Arithmetic(
        string function,
        int arity,
        int line,
        string operation,
        Term left,
        Term right
    )
    {
        try
        {
            return CoreModules.Arithmetic(operation, left, right);
        }
        catch (ErlangException error)
        {
            using var frame = At(function, arity, line);

            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                operation,
                [left, right],
                true
            );
        }
    }

    internal ValueTask<Term> Bif(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            name,
            arguments
        );

    internal ValueTask<Term> ListCall(string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            name,
            arguments
        );

    internal ValueTask<Term> Option(Term options, string key, Term fallback)
        => context.Runtime.Modules.Call(
            context,
            ProplistModuleNames.Module,
            ProplistModuleNames.GetValue,
            Term.A(key),
            options,
            fallback
        );
}
