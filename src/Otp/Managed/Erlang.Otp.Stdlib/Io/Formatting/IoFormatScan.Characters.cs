// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using Erlang.Otp;
using N = Erlang.IoFormatScanNames;
using M = Erlang.IoFormatTextNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private static Term ConvertText(Term text, bool unicode)
    {
        try
        {
            return unicode ? ProcLibReportControlText.Unicode(text)
                : ProcLibReportControlText.Latin1(text, -1);
        }
        catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            throw Invalid();
        }
    }

    private async ValueTask<Term> LimitedLatin(Term text, BigInteger allowed)
    {
        var output = new List<Term>();
        var lookahead = new List<Term>();
        var rest = new Stack<Term>();
        var remainingChars = Subtract(allowed, M.Ellipsis.Length);
        int peek = M.Ellipsis.Length + 1;
        rest.Push(text);
        while (rest.TryPop(out var cell))
        {
            await context.ReduceAsync();
            if (peek == 0) break;
            var target = remainingChars.Sign == 0 ? lookahead : output;
            switch (cell)
            {
                case Nil:
                    break;
                case Cons { Head: Integer code, Tail: var tail } when code.Value >= 0 && code.Value <= M.Latin1Mask:
                    target.Add(code);
                    if (remainingChars.Sign > 0) remainingChars--;
                    else peek--;
                    rest.Push(tail);
                    break;
                case Cons list:
                    rest.Push(list.Tail);
                    rest.Push(list.Head);
                    break;
                case BitString { IsBinary: true } binary:
                    int count = (int)BigInteger.Min((binary.BitLength / 8), remainingChars.Sign > 0 ? remainingChars : peek);
                    target.Add(await Builtin(N.BinaryList, binary.SliceBits(0, count * 8)));
                    if (remainingChars.Sign > 0) remainingChars -= count;
                    else peek -= count;
                    if (count < (binary.BitLength / 8) && peek != 0)
                        rest.Push(binary.SliceBits(count * 8, binary.BitLength - count * 8));
                    break;
                default:
                    throw Invalid();
            }
        }

        return Cons.From(output, peek == 0 ? Term.String(M.Ellipsis) : Cons.From(lookahead));
    }

    private async ValueTask<Term> LimitedUnicode(Term text, BigInteger allowed)
    {
        var output = new List<Term>();
        var lookahead = new List<Term>();
        var remainingChars = Subtract(allowed, M.Ellipsis.Length);
        while (lookahead.Count <= M.Ellipsis.Length)
        {
            Term next = await StringCall(M.Grapheme, text);
            if (next is Nil) break;
            Term item;
            if (next is Cons one)
            {
                item = one.Head;
                text = one.Tail;
            }
            else if (next is TupleTerm { Items: [Atom { Name: CommonAtomNames.Error }, var bad] })
            {
                var head = bad is Cons pair ? pair.Head : bad;
                if (head is not BitString { IsBinary: true, BitLength: > 0 } bytes) throw Invalid();
                item = I(bytes.SliceBits(0, 8).ToArray()[0]);
                Term rest = bytes.SliceBits(8, bytes.BitLength - 8);
                text = bad is Cons list ? Term.List(rest, list.Tail) : rest;
            }
            else throw Invalid();

            if (remainingChars.Sign == 0) lookahead.Add(item);
            else
            {
                output.Add(item);
                remainingChars--;
            }
        }

        return Cons.From(output, lookahead.Count > M.Ellipsis.Length ? Term.String(M.Ellipsis) : Cons.From(lookahead));
    }
}
