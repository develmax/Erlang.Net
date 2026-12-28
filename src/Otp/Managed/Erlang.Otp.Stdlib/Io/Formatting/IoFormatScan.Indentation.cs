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
    private static BigInteger Advance(Term character, BigInteger indent)
        => character is Integer value && value.Value == '\n'
            ? 0 : character is Integer tab && tab.Value == '\t'
                ? Tab(indent) : indent + 1;

    private static BigInteger Tab(BigInteger indent) => (indent + M.Tab) / M.Tab * M.Tab;

    private async ValueTask<Term> Indentation(Term inputText, Term column)
    {
        var work = new Stack<Term>();
        work.Push(inputText);
        while (work.TryPop(out var item))
        {
            await context.ReduceAsync();
            while (item is Cons list)
            {
                if (list.Head is not Integer integer)
                {
                    work.Push(list.Tail);
                    item = list.Head;
                    continue;
                }
                if (integer.Value == '\n') column = I(0);
                else if (column is Integer count) column = new Integer(Advance(integer, count.Value));
                else throw new ErlangException(ErlangErrorReasons.BadArithmetic);
                item = list.Tail;
            }
            if (item is Nil) continue;
            if (item is not BitString { IsBinary: true } binary)
                throw Clause(
                    M.Indent,
                    452,
                    item,
                    column
                );
            column = await IndentBytes(binary, column);
        }

        return column;
    }

    // Keep OTP's byte offsets when a binary contains several tabs or newlines.
    private async ValueTask<Term> IndentBytes(BitString binary, Term column)
    {
        int start = 0;
        int length = 0;
        byte[] bytes = binary.ToArray();

        async ValueTask<BigInteger> Position()
        {
            if (start > bytes.Length - length)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            if (column is not Integer count)
                throw new ErlangException(ErlangErrorReasons.BadArithmetic);

            return count.Value + await Length(new BitString(bytes.AsSpan(start, length)), true);
        }

        foreach (var b in bytes)
        {
            switch (b)
            {
                case (byte)'\n':
                    start = length + 1;
                    length = 0;
                    column = I(0);
                    break;
                case (byte)'\t':
                    column = new Integer(Tab(await Position()));
                    start = ++length;
                    break;
                default:
                    length++;
                    break;
            }
        }

        return new Integer(await Position());
    }
}
