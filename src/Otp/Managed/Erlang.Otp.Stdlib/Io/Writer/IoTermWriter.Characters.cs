// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using W = Erlang.IoTermWriterNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoTermWriter
{
    private async ValueTask<Term> WriteChar(Term input, string name)
    {
        bool latin = name == W.LatinChar;
        bool escaped = name == W.EscapeChar;
        if (input is not Integer number || number.Value < 0 || latin && number.Value > W.LatinMax)
        {
            var source = latin ? Source(W.LatinChar, 1, 1299)
                : escaped ? Source(W.EscapeChar, 1, 1310) : Source(W.WriteChar, 1, 1282);

            throw source.Clause(context, [input]);
        }
        if (!latin && !escaped && number.Value == ' ')
            return Term.String(W.SpaceLiteral);
        var encoding = latin ? W.AllowLatin : escaped ? W.EscapeUnicode : W.AllowUnicode;
        var tail = await Character(
            encoding,
            number,
            I(-1),
            Nil.Value
        );

        return new Cons(I('$'), tail);
    }

    private async ValueTask<Term> WriteString(Term input, Term quote, string encoding)
    {
        var source = encoding switch
        {
            W.AllowLatin => Source(W.LatinString, 2, 1216),
            W.EscapeUnicode => Source(W.EscapeString, 2, 1233),
            _ => Source(W.WriteString, 2, 1098)
        };
        using var scope = source.Enter(context);
        var characters = new List<Integer>();
        while (input is Cons { Head: Integer code } cell)
        {
            await context.ReduceAsync();
            characters.Add(code);
            input = cell.Tail;
        }

        // OTP first checks the entire spine before invoking string_char/4
        // from the right. Preserve that exception order for malformed lists.
        var recursive = Source(W.StringBody, 3, 1238);
        if (input is not Nil)
        {
            using var frame = characters.Count == 0 ? null : recursive.Enter(context);

            throw Source(W.StringBody, 3, 1235).Clause(context, [A(encoding), input, quote]);
        }
        Term result = List(quote);
        for (int index = characters.Count - 1; index >= 0; index--)
        {
            await context.ReduceAsync();
            var code = characters[index];
            using var frame = encoding == W.AllowLatin && code.Value > W.LatinMax && index > 0
                ? recursive.Enter(context) : null;
            result = await Character(
                encoding,
                code,
                quote,
                result
            );
        }

        return new Cons(quote, result);
    }

    private async ValueTask<Term> Character(
        string encoding,
        Integer code,
        Term quote,
        Term tail
    )
    {
        var value = code.Value;
        if (code.Equals(quote) || value == '\\')
            return new Cons(I('\\'), new Cons(code, tail));
        if (value >= ' ' && value <= '~'
            || value >= W.MinNonAscii && (value <= W.LatinMax || encoding == W.AllowUnicode))
            return new Cons(code, tail);
        if (value > W.LatinMax)
        {
            if (encoding != W.EscapeUnicode)
                throw Source(W.StringChar, 4, 1240).Clause(context, [A(encoding), code, quote, tail]);
            var hex = await Call(
                ErlangModuleNames.Module,
                ErlangDataBifNames.IntegerToList,
                code,
                I(16)
            );

            return Cons.From(Cons.Items(Term.String(W.EscapeStart)), Cons.From(Cons.Items(hex), new Cons(I('}'), tail)));
        }
        char escape = value < 0 ? default : (int)value switch
        {
            '\n' => 'n',
            '\r' => 'r',
            '\t' => 't',
            '\v' => 'v',
            '\b' => 'b',
            '\f' => 'f',
            27 => 'e',
            127 => 'd',
            _ => default
        };
        if (escape != default)
            return new Cons(I('\\'), new Cons(I(escape), tail));
        var high = new Integer((value >> 6) + '0');
        var middle = new Integer(((value >> 3) & 7) + '0');
        var low = new Integer((value & 7) + '0');

        return Cons.From([I('\\'), high, middle, low], tail);
    }
}
