// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private static (BigInteger Value, BigInteger State) Xor64(BigInteger value)
    {
        var a = value ^ value >> 12;
        var b = a ^ (a << 25 & ulong.MaxValue);
        var raw = b ^ b >> 27;

        return (raw * 2685821657736338717L & ulong.MaxValue, raw);
    }

    private static BigInteger Rotate(BigInteger word, int count)
        => (word << count & WordMask) | (word >> (Width - count));

    private static BigInteger StarStar(BigInteger value)
        => Rotate(value * 5 & WordMask, 7) * 9 & WordMask;

    private static (BigInteger First, BigInteger Second) AdvancePair(BigInteger first, BigInteger second, bool rotate)
    {
        if (rotate)
        {
            var mixed = first ^ second;

            return (Rotate(first, 24) ^ mixed ^ (mixed << 2 & WordMask), Rotate(mixed, 35));
        }
        second &= WordMask;
        var shifted = (first ^ first << 24) & WordMask;

        return (second, shifted ^ second ^ (shifted >> 11) ^ (second >> 41));
    }

    private static Cons PairState((BigInteger First, BigInteger Second) words)
        => new(new Integer(words.First), new Integer(words.Second));

    private TupleTerm PairStep(string function, Term state)
    {
        if (state is not Cons words)
            throw Clause(function, function switch
            {
                N.ExspNext => 2358,
                N.ExsssNext => 2369,
                _ => 2890
            }, state);
        BigInteger first = IntegerValue(words.Head), second = IntegerValue(words.Tail);
        var next = AdvancePair(first, second, function == N.ExropNext);
        var value = function switch
        {
            N.ExsssNext => StarStar(next.First),
            N.ExropNext => (first + second) & WordMask,
            _ => (next.First + next.Second) & WordMask
        };

        return Term.Tuple(new Integer(value), PairState(next));
    }

    private async ValueTask<Term> PairJump(Term state, bool rotate)
    {
        if (state is not Cons words) throw Clause(rotate ? N.ExropJump : N.ExspNext, rotate ? 2915 : 2358, state);
        BigInteger first = IntegerValue(words.Head), second = IntegerValue(words.Tail);
        BigInteger sum0 = 0, sum1 = 0;
        // Both polynomials are applied from the least significant bit.
        for (int part = 0; part < 2; ++part)
        {
            ulong polynomial = rotate
                ? part == 0 ? 0x211293241fcb12aUL : 0x2618c803e0ff352UL
                : part == 0 ? 0x02f8ea6bc32c797UL : 0x345d2a0f85f788cUL;
            await context.BumpReductionsAsync(Width);
            for (int bit = 0; bit < Width; ++bit)
            {
                if ((polynomial & 1) != 0)
                {
                    sum0 ^= first;
                    sum1 ^= second;
                }
                (first, second) = AdvancePair(first, second, rotate);
                polynomial >>= 1;
            }
        }

        return PairState((sum0, sum1));
    }

    private static (BigInteger First, BigInteger Last) AdvanceRing(BigInteger first, BigInteger second, bool rotate)
    {
        if (rotate)
        {
            var current = second & WordMask;
            var mixed = (first & WordMask) ^ current;

            return (Rotate(mixed, 45), Rotate(current, 44) ^ mixed ^ (mixed << 9 & WordMask));
        }
        var shifted = second ^ (second << 31 & ulong.MaxValue);

        return (first ^ (first >> 30) ^ shifted ^ (shifted >> 11), first);
    }

    private async ValueTask<Term> Reverse(Term list)
        => await context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            N.Reverse,
            list
        );

    private async ValueTask<Term> RingStep(string function, Term state)
    {
        var line = function switch
        {
            N.Exs1024Next => 2539,
            N.ExroStarNext => 2704,
            N.ExroNext => 2716,
            _ => 2725
        };
        if (state is not TupleTerm { Items: [Cons head, var rear] }) throw Clause(function, line, state);
        var rest = head.Tail;
        if (rest is Nil)
        {
            rest = await Reverse(rear);
            rear = Nil.Value;
        }
        if (rest is not Cons second)
        {
            if (function == N.ExroState) throw Match(rest);
            if (rest is Nil) return await ContinueUntilExit();
            throw Clause(function, line, state);
        }
        var raw = IntegerValue(second.Head);
        var (first, last) = AdvanceRing(IntegerValue(head.Head), raw, function != N.Exs1024Next);
        var next = Term.Tuple(new Cons(new Integer(first), second.Tail), new Cons(new Integer(last), rear));

        return function switch
        {
            N.ExroState => next,
            N.ExroNext => Term.Tuple(Term.Tuple(head.Head, second.Head), next),
            N.ExroStarNext => Term.Tuple(new Integer(StarStar(raw)), next),
            _ => Term.Tuple(new Integer(first * 1181783497276652981L & ulong.MaxValue), next)
        };
    }

    private async ValueTask<Term> RingJump(Term state, string jump)
    {
        bool rotate = jump != N.Exs1024Jump;
        var coefficients = jump switch
        {
            N.Jump512 => RandTables.Rotate512,
            N.Jump20 => RandTables.Rotate20,
            _ => RandTables.XorShift
        };
        if (state is not TupleTerm { Items: [var forward, var reverse] })
            throw rotate ? Clause(
                N.PolyJump,
                3412,
                state,
                Term.A(N.ExroState),
                Cons.From(coefficients.Select(x => new Integer(x)))
            )
                : Clause(N.Exs1024Jump, 2578, state);
        var rear = Cons.Items(reverse).Select(IntegerValue).ToArray();
        var words = Cons.Items(forward).Select(IntegerValue).Concat(rear.Reverse()).ToArray();
        if (forward is Cons && words.Length == 1)
        {
            if (rotate) throw Match(Nil.Value);

            return await ContinueUntilExit();
        }
        if (forward is Nil || words.Length < 2)
            throw Clause(rotate ? N.ExroState : N.Exs1024Next, rotate ? 2725 : 2539, state);
        var sum = new BigInteger[rotate ? words.Length : Math.Min(RingSize, words.Length)];
        int head = 0;
        int remaining = rotate ? Width * RingSize : FullWidth * RingSize;
        foreach (ulong coefficient in coefficients)
        {
            await context.BumpReductionsAsync(Width);
            ulong word = coefficient;
            for (int bit = 0; bit < Width && remaining > 0; ++bit, --remaining)
            {
                if ((word & 1) != 0)
                {
                    for (int i = 0; i < sum.Length; ++i)
                        sum[i] ^= words[(head + i) % words.Length];
                }
                int next = (head + 1) % words.Length;
                (words[next], words[head]) = AdvanceRing(words[head], words[next], rotate);
                head = next;
                word >>= 1;
            }
        }
        int split = rotate ? sum.Length : RingSize - rear.Length;
        if (split < 0 || split > sum.Length) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return Term.Tuple(Cons.From(sum.Take(split).Select(x => new Integer(x))),
            Cons.From(sum.Skip(split).Reverse().Select(x => new Integer(x))));
    }

    private const ulong CarryMultiplier = 0x7fa6502UL;
    private const ulong CarryModulus = (CarryMultiplier << 32) - 1;
    private const ulong CarryMask = (1UL << 59) - 1;

    private static ulong Hash(BigInteger input)
    {
        unchecked
        {
            ulong x = (ulong)(input & WordMask);
            x = (x ^ x >> 29) * 0x351afd7ed558ccdUL & WordMask;
            x = (x ^ x >> 29) * 0x0ceb9fe1a85ec53UL & WordMask;

            return x ^ x >> 29;
        }
    }

    private Term Mwc(string function, Term arg)
    {
        if (function == N.MwcSeed)
        {
            if (arg is not Integer seed || seed.Value < 0 || seed.Value > WordMask)
                throw Clause(N.MwcSeed, 3281, arg);

            return new Integer(Hash(seed.Value) + 1);
        }
        if (arg is not Integer n || n.Value <= 0 || n.Value >= CarryModulus)
            throw Clause(function, function switch
            {
                N.Mwc => 3100,
                N.MwcValue32 => 3157,
                N.MwcValue => 3208,
                _ => 3233
            }, arg);
        ulong state = (ulong)n.Value;
        if (function == N.Mwc) return new Integer(CarryMultiplier * (state & uint.MaxValue) + (state >> 32));
        if (function == N.MwcValue32) return new Integer((state ^ state << 8) & uint.MaxValue);
        state ^= state << 4 & CarryMask;
        state ^= state << 27 & CarryMask;

        return function == N.MwcFloat ? new FloatTerm(Math.ScaleB(state & ((1UL << Precision) - 1), -Precision))
            : new Integer(state);
    }
}
