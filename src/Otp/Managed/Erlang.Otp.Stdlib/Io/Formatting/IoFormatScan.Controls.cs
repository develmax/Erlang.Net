// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using N = Erlang.IoFormatScanNames;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private async ValueTask<Term> Control()
    {
        bool negate = Take('-');
        var width = await Field();
        if (negate) width = await Builtin(N.Minus, width);
        bool left = width is Integer number && number.Value.Sign < 0;
        if (left) width = new Integer(-((Integer)width).Value);
        var precision = Take('.') ? await Field() : Term.A(N.None);
        Term pad = Term.I(' ');
        if (Next == '.' && input is Cons { Tail: Cons })
        {
            _ = Pop(ref input);
            pad = remaining is Cons && Take('*') ? Pop(ref remaining) : Pop(ref input);
        }
        string encoding = N.Latin;
        string strings = N.True;
        Term order = Term.A(N.Undefined);
        while (true)
        {
            await context.ReduceAsync();
            if (Take('t')) encoding = N.Unicode;
            else if (Take('l')) strings = N.False;
            else if (Take('k')) order = Term.A(N.Ordered);
            else if (remaining is Cons && Take('K')) order = Pop(ref remaining);
            else break;
        }
        Term values = Next switch
        {
            'w' or 'p' or 's' or 'e' or 'f' or 'g' or 'b' or 'B' or '+' or '#' or 'c' or 'i'
                when remaining is Cons => Term.List(Pop(ref remaining)),
            'P' or 'W' or 'x' or 'X' when remaining is Cons { Tail: Cons } =>
                Term.List(Pop(ref remaining), Pop(ref remaining)),
            '~' or 'n' when remaining is Nil or Cons => Nil.Value,
            _ => throw Clause(
                N.Control,
                290,
                input,
                remaining
            )
        };

        return new MapTerm([
            new(Term.A(N.Width), width),
            new(Term.A(N.Adjust), Term.A(left ? N.Left : N.Right)),
            new(Term.A(N.Precision), precision),
            new(Term.A(N.Pad), pad),
            new(Term.A(N.Encoding), Term.A(encoding)),
            new(Term.A(N.Strings), Term.A(strings)),
            new(Term.A(N.MapsOrder), order),
            new(Term.A(N.Character), Pop(ref input)),
            new(Term.A(N.Args), values)
        ]);
    }
}
