// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private const int FractionBits = 52;
    private const int ExponentMask = 0x7ff;
    private const int ExponentBias = 0x3ff;
    private const ulong MantissaMask = (1UL << FractionBits) - 1;
    private const int Hexadecimal = 16;

    private async ValueTask<Term> BitCount(Term input)
    {
        if (input is not Integer and not FloatTerm) return Term.I(FullWidth);
        BigInteger value = input is Integer integer ? integer.Value : new BigInteger(Math.Floor(((FloatTerm)input).Value));
        // For negative inputs the source's zero-bit comparison never
        // succeeds. Keep that recursion interruptible by a process exit.
        if (value.Sign < 0) return await ContinueUntilExit();

        return Term.I(Math.Min(value.GetBitLength(), FullWidth));
    }

    private Term MakeFloat(Term sign, Term exponent, Term mantissa)
    {
        if (sign is not Integer s || exponent is not Integer e || mantissa is not Integer m)
            throw Error(
                N.MakeFloat,
                3,
                3767,
                Term.A(ErlangErrorReasons.BadArgument)
            );
        ulong bits = (ulong)(s.Value & 1) << 63 | (ulong)(e.Value & ExponentMask) << FractionBits | (ulong)(m.Value & MantissaMask);
        double value = BitConverter.UInt64BitsToDouble(bits);
        if (double.IsFinite(value)) return new FloatTerm(value);
        byte[] bytes = new byte[sizeof(double)];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, bits);
        throw Error(
            N.MakeFloat,
            3,
            3767,
            Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), BitString.FromOwnedBytes(bytes))
        );
    }

    private async ValueTask<Term> FloatString(Term input)
    {
        using var frame = Frame(N.FloatString, 1, 3772);
        double number = Number(await Bif(N.ErlFloat, input));
        ulong bits = BitConverter.DoubleToUInt64Bits(number);
        int exponent = (int)(bits >> FractionBits & ExponentMask);
        char sign = bits >> 63 == 0 ? '+' : '-';

        return Term.String(string.Create(CultureInfo.InvariantCulture,
            $"{sign}{(exponent == 0 ? '0' : '1')}.{bits & MantissaMask:x13}E{exponent - ExponentBias}"));
    }

    private async ValueTask<Term> FormatJump(Term input)
    {
        // Equivalent to the fixed global, byte-oriented capture
        // 0x([a-zA-Z0-9]+). Integer parsing and errors use the runtime BIF.
        byte[] data = (await BinaryWrapperOutput.Flatten(context, input)).ToArray();
        var matches = new List<(int Offset, int Count)>();
        for (int i = 0; i + 2 < data.Length; ++i)
        {
            if (i % Slice == 0) await context.BumpReductionsAsync(Slice);
            if (data[i] != '0' || data[i + 1] != 'x') continue;
            int start = i + 2, end = start;
            while (end < data.Length && char.IsAsciiLetterOrDigit((char)data[end])) ++end;
            if (end == start) continue;
            matches.Add((start, end - start));
            i = end - 1;
        }
        if (matches.Count == 0)
            throw Error(
                N.FormatJump,
                1,
                3450,
                Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), Term.A(N.NoMatch))
            );
        BigInteger polynomial = 0;
        for (int i = matches.Count - 1; i >= 0; --i)
        {
            var (offset, length) = matches[i];
            using var frame = Frame(N.FormatMatches, 2, 3456);
            var word = await Bif(N.FromBinary, new BitString(data.AsSpan(offset, length)), Term.I(Hexadecimal));
            polynomial = polynomial << FullWidth | IntegerValue(word);
        }
        while (!polynomial.IsZero)
        {
            var word = (polynomial & WordMask) | (BigInteger.One << Width);
            var digits = await Bif(N.IntegerList, new Integer(word), Term.I(Hexadecimal));
            _ = await IoFormatRequests.Format(context, Term.String(N.JumpFormat), Term.List(digits));
            polynomial >>= Width;
        }

        return Term.A(N.Ok);
    }
}
