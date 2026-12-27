// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private const double NormalTail = 3.6541528853610087963519472518;
    private const int RandomFractionBits = 51;

    private async ValueTask<double> MathCall(string name, Term input)
        => Number(await context.Runtime.Modules.Call(
            context,
            MathNativeNames.Module,
            name,
            input
        ));

    private async ValueTask<Term> Scale(Term mean, Term variance, Term sample)
    {
        double factor = await MathCall(N.Sqrt, variance);

        return new FloatTerm(Number(mean) + factor * Number(sample));
    }

    private async ValueTask<Term> Normal(Term state)
    {
        while (true)
        {
            if (state is not TupleTerm { Items: [MapTerm handler, var raw] } || Field(handler, N.Next) is not { } next)
                throw Clause(N.Get52, 3472, state);
            var result = await Step(next, raw);
            bool negative;
            BigInteger magnitude;
            if (Field(handler, N.Bits) is { } width)
            {
                int shift = WidthValue(width) - RandomFractionBits;
                negative = (result.Word & (BigInteger.One << (shift - 1))) != 0;
                magnitude = result.Word >> shift;
            }
            else
            {
                negative = (result.Word & (BigInteger.One << RandomFractionBits)) != 0;
                magnitude = result.Word & Mask(RandomFractionBits);
            }
            state = Term.Tuple(handler, result.Raw);
            int index = (int)(magnitude & byte.MaxValue);
            var (limit, scale) = RandTables.KiWi[index];
            double draw = Number(magnitude) * scale;
            if (negative) draw = -draw;
            if (magnitude < limit) return Term.Tuple(new FloatTerm(draw), state);
            await context.ReduceAsync();
            if (index == 0)
            {
                while (true)
                {
                    var u = Pair(await Uniform(null, state));
                    double x = -(1 / NormalTail) * await MathCall(N.Log, u.Items[0]);
                    var v = Pair(await Uniform(null, u.Items[1]));
                    double y = -await MathCall(N.Log, v.Items[0]);
                    state = v.Items[1];
                    if (y + y > x * x)
                        return Term.Tuple(new FloatTerm(negative ? -NormalTail - x : NormalTail + x), state);
                    await context.ReduceAsync();
                }
            }
            var uniform = Pair(await Uniform(null, state));
            double fi = RandTables.Fi[index];
            double y0 = (RandTables.Fi[index - 1] - fi) * Number(uniform.Items[0]) + fi;
            state = uniform.Items[1];
            if (y0 < await MathCall(N.Exp, new FloatTerm(-0.5 * draw * draw)))
                return Term.Tuple(new FloatTerm(draw), state);
        }
    }

    private async ValueTask<Term> Shuffle(Term input, Term state)
    {
        if (input is not Cons and not Nil || state is not TupleTerm { Items: [var handler, var raw] })
            throw Clause(
                N.ShuffleS,
                1946,
                input,
                state
            );
        Term? bits = Field(handler, N.Bits);
        Term? max = Field(handler, N.Max);
        if (Field(handler, N.Next) is not { } next || bits == null && max == null)
            throw Clause(
                N.ShuffleInit,
                2088,
                raw,
                handler
            );
        int weak = bits == null ? 2 : Field(handler, N.Weak) is { } low ? WidthValue(low) : 0;
        BigInteger initial = bits == null ? IntegerValue(max!) : Mask(WidthValue(bits));
        ulong mask = (ulong)(initial >> weak & WordMask);
        ulong cache = 1;

        async ValueTask<int> Take(int count)
        {
            while (cache < 1UL << count)
            {
                if (weak is < 0 or > 3)
                    throw Clause(N.ShuffleWord, 2108, new Cons(raw, Term.Tuple(next, Term.I(weak), new Integer(mask))));
                var pair = await Apply(next, raw);
                if (pair is not TupleTerm { Items: [Integer word, var updated] })
                    throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), pair));
                cache = (ulong)(word.Value >> weak & mask) | (mask + 1);
                raw = updated;
                await context.ReduceAsync();
            }
            int value = (int)(cache & ((1UL << count) - 1));
            cache >>= count;

            return value;
        }

        var pending = new Stack<Term>();
        pending.Push(input);
        Term accumulator = Nil.Value;
        while (pending.TryPop(out var group))
        {
            if (group is Nil) continue;
            if (group is not Cons a) throw Clause(
                N.ShuffleS,
                1946,
                input,
                state
            );
            if (a.Tail is Nil)
            {
                accumulator = new Cons(a.Head, accumulator);
                continue;
            }
            if (a.Tail is not Cons b) throw Clause(
                N.ShuffleS,
                1946,
                input,
                state
            );
            if (b.Tail is Nil)
            {
                accumulator = await Take(1) == 0 ? new Cons(b.Head, new Cons(a.Head, accumulator))
                    : new Cons(a.Head, new Cons(b.Head, accumulator));
                continue;
            }
            if (b.Tail is not Cons c) throw Clause(
                N.ShuffleS,
                1946,
                input,
                state
            );
            if (c.Tail is Nil)
            {
                int choice;
                do choice = await Take(3); while (choice >= 6);
                var (first, second, third) = choice switch
                {
                    0 => (c.Head, b.Head, a.Head),
                    1 => (b.Head, c.Head, a.Head),
                    2 => (c.Head, a.Head, b.Head),
                    3 => (a.Head, c.Head, b.Head),
                    4 => (b.Head, a.Head, c.Head),
                    _ => (a.Head, b.Head, c.Head)
                };
                accumulator = new Cons(first, new Cons(second, new Cons(third, accumulator)));
                continue;
            }
            // Partition by pairs of low bits. Each bucket is built in reverse
            // and consumed in index order before the next sibling.
            Term[] buckets = [Nil.Value, Nil.Value, Nil.Value, Nil.Value];
            while (group is Cons cell)
            {
                int index = await Take(2);
                buckets[index] = new Cons(cell.Head, buckets[index]);
                group = cell.Tail;
            }
            if (group is not Nil) throw Clause(
                N.ShuffleS,
                1946,
                input,
                state
            );
            for (int i = buckets.Length - 1; i >= 0; --i)
                if (buckets[i] is Cons) pending.Push(buckets[i]);
        }

        return Output(accumulator, handler, raw);
    }
}
