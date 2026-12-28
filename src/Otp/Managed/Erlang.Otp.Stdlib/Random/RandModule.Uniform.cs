// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private const int Precision = 53;
    private const int RealBits = 56;
    private const int RealLastBlock = -1008;
    private const int RealMinimumBits = 42;

    private static Term? Field(Term handler, string key)
        => handler is MapTerm map && map.TryGet(Term.A(key), out var result) ? result : null;

    private static int WidthValue(Term value)
    {
        var bits = IntegerValue(value);
        if (bits < -int.MaxValue / BitStringLayout.BitsPerByte || bits > int.MaxValue / BitStringLayout.BitsPerByte)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);

        return (int)bits;
    }

    private async ValueTask<(BigInteger Word, Term Raw)> Step(Term next, Term state)
    {
        var pair = Pair(await Apply(next, state));

        return (IntegerValue(pair.Items[0]), pair.Items[1]);
    }

    private ValueTask<Term> Uniform(Term? upper, Term state)
    {
        if (state is TupleTerm { Items: [MapTerm handler, var raw] }
            && (upper == null || upper is Integer range && range.Value.Sign > 0))
        {
            if (Field(handler, upper == null ? N.Uniform : N.UniformN) is { } callback)
                return upper == null ? Apply(callback, state) : Apply(callback, upper, state);
            if (Field(handler, N.Next) != null && (Field(handler, N.Bits) != null || Field(handler, N.Max) != null))
                return Draw(
                    handler,
                    raw,
                    upper,
                    null
                );
        }
        throw upper == null ? Clause(N.UniformS, 1191, state) : Clause(
            N.UniformS,
            1235,
            upper,
            state
        );
    }

    private async ValueTask<Term> Draw(
        Term handler,
        Term raw,
        Term? upper,
        string? builtIn
    )
    {
        Term? next = Field(handler, N.Next);
        Term? bits = Field(handler, N.Bits);
        while (true)
        {
            BigInteger value;
            if (builtIn == null)
                (value, raw) = await Step(next!, raw);
            else
            {
                var pair = builtIn == N.ExroStarNext ? Pair(await RingStep(builtIn, raw)) : PairStep(builtIn, raw);
                value = IntegerValue(pair.Items[0]);
                raw = pair.Items[1];
            }
            if (builtIn == null && bits == null)
            {
                var max = IntegerValue(Field(handler, N.Max)!);
                if (upper is Integer bound && bound.Value <= max)
                    return Output(new Integer(value % bound.Value + 1), handler, raw);
                var fraction = Number(value) / Number(max + 1);
                if (upper == null) return Output(new FloatTerm(fraction), handler, raw);
                var scaled = fraction * Number(upper);
                if (!double.IsFinite(scaled)) throw new ErlangException(ErlangErrorReasons.BadArithmetic);

                return Output(new Integer(new BigInteger(scaled) + 1), handler, raw);
            }

            int width = builtIn != null ? Width : WidthValue(bits!);
            if (upper == null)
                return Output(new FloatTerm(Math.ScaleB(Number(value >> (width - Precision)), -Precision)), handler, raw);
            BigInteger limit = IntegerValue(upper);
            if (limit.IsZero) throw new ErlangException(ErlangErrorReasons.BadArithmetic);
            BigInteger slack = (BigInteger.One << width) - limit;
            if (slack.Sign < 0)
            {
                if (next == null || bits == null)
                    throw Clause(
                        N.UniformRange,
                        789,
                        upper,
                        handler,
                        raw,
                        new Integer(value)
                    );

                return await LargeRange(
                    limit,
                    handler,
                    raw,
                    value,
                    next,
                    WidthValue(bits)
                );
            }
            var residue = value < limit ? value : value % limit;
            if (value - residue <= slack) return Output(new Integer(residue + 1), handler, raw);
            await context.ReduceAsync();
        }
    }

    private static Term Output(Term value, Term handler, Term raw)
        => Term.Tuple(value, Term.Tuple(handler, raw));

    private async ValueTask<Term> LargeRange(
        BigInteger limit,
        Term handler,
        Term raw,
        BigInteger value,
        Term next,
        int width
    )
    {
        int weak = Field(handler, N.Weak) is { } low ? WidthValue(low) : 0;
        int shift = width - weak;
        var keep = ~Mask(weak);
        bool power = (limit & (limit - 1)) == 0;
        while (true)
        {
            BigInteger need = limit >> (power ? width : width - 2);
            int generated = width;
            while (need > 1)
            {
                var step = await Step(next, raw);
                raw = step.Raw;
                // A handler with no usable bits cannot finish a wide draw.
                // Continue requesting words so its own errors are observable.
                if (shift > 0)
                {
                    value = ((value & keep) << shift) | step.Word;
                    need >>= shift;
                    generated += shift;
                }
                await context.ReduceAsync();
            }
            var residue = power ? value & (limit - 1) : value % limit;
            if (power || value - residue <= (BigInteger.One << generated) - limit)
                return Output(new Integer(residue + 1), handler, raw);
            (value, raw) = await Step(next, raw);
        }
    }

    private async ValueTask<Term> Real(Term state)
    {
        if (state is not TupleTerm { Items: [MapTerm handler, var raw] }
            || Field(handler, N.Next) is not { } next
            || Field(handler, N.Bits) == null && Field(handler, N.Max) == null)
            throw Clause(N.RealS, 1385, state);
        var bits = Field(handler, N.Bits);
        int width = bits == null ? RealBits : WidthValue(bits);
        int exponent = 0;
        while (true)
        {
            var step = await Step(next, raw);
            raw = step.Raw;
            BigInteger word = bits == null && exponent != -RealBits
                ? step.Word & Mask(RealBits) : step.Word >> (width - RealBits);
            exponent -= RealBits;
            if (word >= BigInteger.One << (Precision - 1))
            {
                int remove = Math.Min(RealBits - Precision, (int)word.GetBitLength() - Precision);

                return Output(new FloatTerm(Math.ScaleB(Number(word >> remove), exponent + remove)), handler, raw);
            }
            if (exponent == RealLastBlock - RealBits && word < BigInteger.One << RealMinimumBits)
            {
                exponent = 0;
                continue;
            }
            if (word.IsZero)
            {
                await context.ReduceAsync();
                continue;
            }

            int missing = Precision - (int)word.GetBitLength();
            var extra = await Step(next, raw);
            var tail = bits == null && exponent != -RealBits ? extra.Word & Mask(RealBits) : extra.Word;
            var mantissa = (word << missing) | (tail >> (width - missing));

            return Output(new FloatTerm(Math.ScaleB(Number(mantissa), exponent - missing)), handler, extra.Raw);
        }
    }

    private async ValueTask<Term> Bytes(Term count, Term state)
    {
        if (count is not Integer n || n.Value.Sign < 0 || state is not TupleTerm { Items: [MapTerm handler, var raw] })
            throw Clause(
                N.BytesS,
                1605,
                count,
                state
            );
        if (Field(handler, N.Bytes) is { } callback) return await Apply(callback, count, state);
        if (Field(handler, N.Next) is not { } next)
            throw Clause(
                N.BytesS,
                1605,
                count,
                state
            );
        int bits, weak;
        if (Field(handler, N.Bits) is { } width)
        {
            bits = WidthValue(width);
            weak = Field(handler, N.Weak) is { } low ? WidthValue(low) : 0;
        }
        else if (Field(handler, N.Max) is Integer max && max.Value >= WordMask)
        {
            bits = Width;
            weak = 2;
        }
        else throw Clause(
            N.BytesS,
            1605,
            count,
            state
        );
        int perWord = (bits - weak) >> 3;
        if (n.Value > int.MaxValue / BitStringLayout.BitsPerByte)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        var bytes = new byte[(int)n.Value];
        const int batchSize = 4;
        var words = new Term[batchSize];
        int offset = 0, iterations = 0;
        int goodBits = perWord * BitStringLayout.BitsPerByte;
        // The final draw uses the useful bit count as its alignment. OTP
        // consumes it even when the caller asks for an empty binary.
        do
        {
            // bytes_r/8 obtains all four results before evaluating the
            // binary fields. A later callback can fail before a type error
            // in an earlier value. Zero-width words still consume state.
            int batch = batchSize * perWord < bytes.Length - offset ? batchSize : 1;
            for (int i = 0; i < batch; ++i)
            {
                var pair = Pair(await Apply(next, raw));
                words[i] = pair.Items[0];
                raw = pair.Items[1];
            }
            for (int i = 0; i < batch; ++i)
            {
                int left = bytes.Length - offset;
                int length = Math.Min(left, perWord);
                int shift = left > perWord ? bits - goodBits : goodBits - length * BitStringLayout.BitsPerByte;
                BigInteger word = IntegerValue(words[i]) >> shift;
                if (length < 0) throw new ErlangException(ErlangErrorReasons.BadArgument);
                for (int j = length - 1; j >= 0; --j)
                {
                    bytes[offset + j] = (byte)(word & byte.MaxValue);
                    word >>= BitStringLayout.BitsPerByte;
                }
                offset += length;
                if (++iterations % Slice == 0) await context.BumpReductionsAsync(Slice);
            }
        } while (offset < bytes.Length);

        return Output(BitString.FromOwnedBytes(bytes), handler, raw);
    }
}
