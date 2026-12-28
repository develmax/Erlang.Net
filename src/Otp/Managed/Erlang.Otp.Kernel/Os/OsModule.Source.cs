// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule
{
    private IDisposable Site(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            OsNativeNames.Module,
            function,
            arity,
            Term.List(
                Term.Tuple(A(ErlangSourceLocationNames.File), Term.String(Source)),
                Term.Tuple(A(ErlangSourceLocationNames.Line), Term.I(line))
            ),
            new object()
        );

    private ErlangException BadArgument(string function, IReadOnlyList<Term> arguments, Term? cause = null)
    {
        using var site = Site(function, arguments.Count, cause is null ? L.WithInfo : L.WithCause);
        var metadata = new Dictionary<Term, Term> { [A(RuntimeExceptionNames.Module)] = A(OsNativeNames.Formatter) };
        if (cause is not null)
            metadata.Add(A(OsNativeNames.Cause), cause);

        return new ErlangException(ErlangErrorReasons.BadArgument)
            .WithCapturedStack(context.CaptureErrorStack(Cons.From(arguments), new MapTerm(metadata)));
    }

    private ErlangException Error(Term reason) => context.CaptureSourceFailure(new ErlangException(reason));
}
