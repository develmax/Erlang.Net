// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule
{
    private static Term Location(int line) => Term.List(
        Term.Tuple(A(ErlangSourceLocationNames.File), Term.String(GenFile)),
        Term.Tuple(A(ErlangSourceLocationNames.Line), Term.I(line))
    );

    private IDisposable Site(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            GenLibraryNames.Module,
            function,
            arity,
            Location(line),
            new object()
        );

    private ErlangException Clause(string function, Term[] args, int line)
        => At(
            new ErlangException(ErlangErrorReasons.FunctionClause),
            function,
            Cons.From(args),
            line
        );

    private ErlangException BadArgument(string function, int arity, int line)
        => At(
            new ErlangException(ErlangErrorReasons.BadArgument),
            function,
            Term.I(arity),
            line
        );

    private ErlangException StopWith(
        string function,
        int arity,
        int line,
        Term reason
    )
        => At(
            new ErlangException(reason, ErlangExceptionClasses.Exit),
            function,
            Term.I(arity),
            line
        );

    private ErlangException Unexpected(
        string function,
        int arity,
        int line,
        Term value
    )
        => At(
            new ErlangException(Term.Tuple(A(CaseClause), value)),
            function,
            Term.I(arity),
            line
        );

    private ErlangException At(
        ErlangException error,
        string function,
        Term arguments,
        int line
    )
    {
        var frames = new List<Term>
        {
            Term.Tuple(
                A(GenLibraryNames.Module),
                A(function),
                arguments,
                Location(line)
            )
        };
        var caller = context.CaptureExecutionChain();
        object? previous = null;
        while (caller is not null && frames.Count < context.Runtime.BacktraceDepth)
        {
            if (caller.ContinuationIdentity is null || !ReferenceEquals(previous, caller.ContinuationIdentity))
            {
                frames.Add(Term.Tuple(
                    A(caller.Module),
                    A(caller.Function),
                    caller.HostHandlerArguments is { } args ? Cons.From(args) : Term.I(caller.Arity),
                    caller.HostHandlerArguments is null ? caller.SourceLocation ?? Nil.Value : Nil.Value
                ));
            }
            previous = caller.ContinuationIdentity;
            caller = caller.Parent;
        }

        return error.WithCapturedStack(Cons.From(frames));
    }
}
