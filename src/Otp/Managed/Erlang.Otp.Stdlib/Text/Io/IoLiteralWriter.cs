// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// Modified: C# implementation of the Unicode write_char/1, write_string/1,2
// path of OTP-29.2.1 lib/stdlib/src/io_lib.erl for internal use.
// See licenses/OTP-LICENSE.txt and the retained upstream source.
namespace Erlang;

internal static class IoLiteralWriter
{
    private const string Module = "io_lib";
    private const string WriteChar = "write_char";
    private const string WriteString = "write_string";
    private const string WriteStringTail = "write_string1";
    private const string Unicode = "unicode_as_unicode";
    private const int NoQuote = -1;
    private const int FirstUnescaped = 160;
    private const int OctalBits = 3;
    private const int OctalMask = 7;

    internal static Term Character(ProcessContext context, Term source)
    {
        if (source is not Integer c || c.Value < 0)
            throw new CollectionFrame(
                Module,
                WriteChar,
                1,
                1282
            ).Clause(context, [source]);
        if (c.Value == ' ')
            return Term.String("$\\s");

        List<Term> result = [Term.I('$')];
        Append(result, c, NoQuote);

        return Cons.From(result);
    }

    internal static Term Quoted(ProcessContext context, Term source, int quote)
    {
        List<Term> result = [Term.I(quote)];
        while (source is Cons cell && cell.Head is Integer c)
        {
            Append(result, c, quote);
            source = cell.Tail;
        }
        if (source is not Nil)
        {
            using var write = new CollectionFrame(
                Module,
                WriteString,
                2,
                1098
            ).Enter(context);
            using var previous = result.Count == 1 ? null : new CollectionFrame(
                Module,
                WriteStringTail,
                3,
                1238
            ).Enter(context);
            var frame = new CollectionFrame(
                Module,
                WriteStringTail,
                3,
                1235
            );

            throw frame.Clause(context, [Term.A(Unicode), source, Term.I(quote)]);
        }
        result.Add(Term.I(quote));

        return Cons.From(result);
    }

    private static void Append(List<Term> result, Integer character, int quote)
    {
        var code = character.Value;
        if (code == quote || code == '\\')
        {
            result.Add(Term.I('\\'));
            result.Add(character);

            return;
        }
        if (code >= ' ' && code <= '~' || code >= FirstUnescaped)
        {
            result.Add(character);

            return;
        }

        result.Add(Term.I('\\'));
        if (code >= 0)
        {
            char escape = (int)code switch
            {
                '\n' => 'n',
                '\r' => 'r',
                '\t' => 't',
                '\v' => 'v',
                '\b' => 'b',
                '\f' => 'f',
                27 => 'e',
                127 => 'd',
                _ => '\0'
            };
            if (escape != '\0')
            {
                result.Add(Term.I(escape));

                return;
            }
        }

        // OTP does not mask the high octal digit, even for a negative
        // integer accepted by write_string1/3.
        result.Add(new Integer((code >> (2 * OctalBits)) + '0'));
        result.Add(new Integer(((code >> OctalBits) & OctalMask) + '0'));
        result.Add(new Integer((code & OctalMask) + '0'));
    }
}
