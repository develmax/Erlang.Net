// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private static Term Location(int line)
        => Term.List(
            Term.Tuple(A(ErlangSourceLocationNames.File), Term.String(Source)),
            Term.Tuple(A(ErlangSourceLocationNames.Line), Term.I(line))
        );

    private IDisposable Site(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            FilenameLibraryNames.Module,
            function,
            arity,
            Location(line),
            new object()
        );

    private ErlangException Clause(string function, int line, params Term[] arguments)
        => At(
            A(ErlangErrorReasons.FunctionClause),
            function,
            Cons.From(arguments),
            line
        );

    private ErlangException Unexpected(
        string function,
        int arity,
        int line,
        Term value
    )
        => At(
            Term.Tuple(A(CaseClause), value),
            function,
            Term.I(arity),
            line
        );

    private ErlangException At(
        Term reason,
        string function,
        Term arguments,
        int line,
        IEnumerable<int>? pending = null
    )
    {
        var frames = new List<Term>();
        var name = A(FilenameLibraryNames.Module);
        frames.Add(Term.Tuple(
            name,
            A(function),
            arguments,
            Location(line)
        ));
        if (pending is not null)
        {
            // ERTS drops adjacent copies of the same return address.
            int previousLine = 0;
            foreach (var callerLine in pending)
            {
                if (frames.Count >= context.Runtime.BacktraceDepth)
                    break;
                if (callerLine == previousLine)
                    continue;
                frames.Add(Term.Tuple(
                    name,
                    A(DoFlatten),
                    Term.I(2),
                    Location(callerLine)
                ));
                previousLine = callerLine;
            }
        }

        object? previous = null;
        var caller = context.CaptureExecutionChain();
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

        return new ErlangException(reason).WithCapturedStack(Cons.From(frames));
    }
}
