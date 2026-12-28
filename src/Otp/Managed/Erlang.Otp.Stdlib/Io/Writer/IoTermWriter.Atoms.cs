// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using W = Erlang.IoTermWriterNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoTermWriter
{
    private async ValueTask<Term> WriteAtom(Term atom, bool latin)
    {
        Term chars;
        using (Source(W.MaybeQuoted, 2, 1034).Enter(context))
            chars = await Call(ErlangModuleNames.Module, ErlangAtomBifNames.AtomToList, atom);
        bool quoted;
        using (Source(W.MaybeQuoted, 2, 1035).Enter(context))
            quoted = await Quote(atom, chars);

        return quoted ? await WriteString(chars, I('\''), latin ? W.EscapeUnicode : W.AllowUnicode) : chars;
    }

    private static bool Lower(int code) => code is >= 'a' and <= 'z' or >= 'ß' and <= 'ÿ' and not '÷';

    private static bool NameChar(int code) => Lower(code)
        || code is >= 'A' and <= 'Z' or >= 'À' and <= 'Þ' and not '×' or >= '0' and <= '9' or '_' or '@';

    private async ValueTask<bool> Quote(Term atom, Term chars)
    {
        Term reserved;
        using (Source(W.QuoteAtom, 2, 1050).Enter(context))
            reserved = await Call(ErlScannerNames.Module, ErlScannerNames.Reserved, atom);
        if (reserved is Atom { Name: W.True })
            return true;
        if (reserved is not Atom { Name: W.False })
            throw Source(W.QuoteAtom, 2, 1050).Case(context, reserved);
        if (chars is Nil)
            return true;
        if (chars is not Cons { Head: Integer first, Tail: var rest })
            throw Source(W.QuoteAtom, 2, 1053).Case(context, chars);
        if (first.Value < 0 || first.Value > W.LatinMax || !Lower((int)first.Value))
            return true;
        using (Source(W.QuoteAtom, 2, first.Value <= 'z' ? 1055 : 1057).Enter(context))
        {
            while (rest is Cons { Head: Integer next } cell)
            {
                await context.ReduceAsync();
                if (next.Value < 0 || next.Value > W.LatinMax || !NameChar((int)next.Value))
                    return true;
                rest = cell.Tail;
            }
            if (rest is not Nil)
                throw Source(W.NameChars, 1, 1063).Clause(context, [rest]);
        }

        return false;
    }
}
