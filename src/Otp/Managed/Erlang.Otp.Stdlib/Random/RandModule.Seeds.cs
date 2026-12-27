// Derived from Erlang/OTP 29.2.1 lib/stdlib/src/rand.erl. Copyright Ericsson AB 2015-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using N = Erlang.RandNames;

namespace Erlang;

internal sealed partial class RandModule
{
    private const int RingSize = 16;
    private const int Width = 58;
    private const int FullWidth = 64;
    private const int Slice = 256;
    private const ulong WordMask = (1UL << Width) - 1;
    private const long PrimeA = 4294967197;
    private const long PrimeB = 4294967231;
    private const long PrimeC = 4294967279;
    private const int PackedWidth = 21;

    private static BigInteger Mask(int bits) => (BigInteger.One << bits) - 1;

    private readonly record struct Triple(BigInteger A, BigInteger B, BigInteger C);

    private async ValueTask<Triple> DefaultSeed()
    {
        var input = Term.Tuple(context.Self, await Bif(N.Unique), await Bif(N.Clock));
        var bytes = (BitString)await Bif(N.Digest, await Bif(N.Encode, input));
        var code = new BigInteger(bytes.ToArray(), isUnsigned: true, isBigEndian: true);

        // The original packs the digest into consecutive 43, 43 and 42 bit fields.
        return new Triple(code >> 85, code >> 42 & Mask(43), code & Mask(42));
    }

    private string Algorithm(Term value, bool allowDefault, int line)
    {
        using var frame = Frame(N.SeedS, allowDefault ? 2 : 1, line);

        return value switch
        {
            Atom { Name: N.Default } when allowDefault => N.Exsss,
            Atom { Name: N.Exs64 or N.ExsPlus or N.Exsp or N.Exsss or N.Exs1024 or N.Exs1024s or N.Exrop or N.Exro or N.Dummy } atom => atom.Name,
            _ => throw Clause(N.MakeAlgorithm, 2134, value)
        };
    }

    private async ValueTask<Term> Seed(Term algorithm, Term? initial)
    {
        if (initial == null)
        {
            if (algorithm is TupleTerm { Items: [MapTerm, _] }) return algorithm;
            if (algorithm is TupleTerm { Items: [Atom name, var state] })
                return Term.Tuple(Handler(Algorithm(name, false, 1002)), state);
            var seed = await DefaultSeed();
            initial = Term.Tuple(new Integer(seed.A), new Integer(seed.B), new Integer(seed.C));
        }
        string alg = Algorithm(algorithm, true, 1085);
        using var frame = Frame(N.SeedS, 2, 1086);

        return Term.Tuple(Handler(alg), SeedRaw(alg, initial));
    }

    private Term SeedRaw(string algorithm, Term seed)
    {
        var (function, line) = algorithm switch
        {
            N.Exs64 => (N.Exs64Seed, 2185),
            N.Exsp or N.ExsPlus => (N.ExsPlusSeed, 2250),
            N.Exsss => (N.ExsssSeed, 2269),
            N.Exs1024 or N.Exs1024s => (N.Exs1024Seed, 2499),
            N.Exro => (N.ExroSeed, 2689),
            N.Exrop => (N.ExropSeed, 2859),
            _ => (N.DummySeed, 2949)
        };
        if (seed is TupleTerm { Items: [var a, var b, var c] })
            return TripleSeed(algorithm, new Triple(IntegerValue(a), IntegerValue(b), IntegerValue(c)));
        if (seed is not (Integer or Cons or Nil)) throw Clause(function, line, seed);
        if (algorithm == N.Dummy)
        {
            return seed switch
            {
                Integer x => new Integer(Split(x.Value).Value & WordMask),
                Nil => throw Error(
                    function,
                    1,
                    2952,
                    Term.A(N.ZeroSeed)
                ),
                Cons { Head: Integer x, Tail: Nil } => new Integer(x.Value & WordMask),
                Cons { Head: Integer } => throw Error(
                    function,
                    1,
                    2956,
                    Term.A(N.TooMany)
                ),
                _ => throw Error(
                    function,
                    1,
                    2958,
                    Term.A(N.NonInteger)
                )
            };
        }

        int count = algorithm switch
        {
            N.Exs64 => 1,
            N.Exs1024 or N.Exs1024s or N.Exro => RingSize,
            _ => 2
        };
        ulong mask = algorithm is N.Exs64 or N.Exs1024 or N.Exs1024s ? ulong.MaxValue : WordMask;
        var words = new Term[count];
        if (seed is Integer integer)
            Fill(words, integer.Value, mask);
        else
        {
            using var frame = Frame(function, 1, line + 1);
            FillNonzero(words, seed, mask);
        }

        return count switch
        {
            1 => words[0],
            2 => new Cons(words[0], words[1]),
            _ => Term.Tuple(Cons.From(words), Nil.Value)
        };
    }

    private void FillNonzero(Term[] words, Term seed, ulong mask)
    {
        bool nonzero = false;
        int index = 0;
        while (seed is Cons cell)
        {
            if (index == words.Length) throw Error(
                N.SeedNonzero,
                4,
                3309,
                Term.A(N.TooMany)
            );
            if (cell.Head is not Integer integer) throw Error(
                N.SeedNonzero,
                4,
                3320,
                Term.A(N.NonInteger)
            );
            var word = integer.Value & mask;
            nonzero |= !word.IsZero;
            words[index++] = new Integer(word);
            seed = cell.Tail;
        }
        if (seed is not Nil)
            throw Clause(
                N.SeedNonzero,
                3306,
                Term.I(words.Length - index),
                seed,
                Term.I(mask == WordMask ? Width : FullWidth),
                CoreModules.Boolean(nonzero)
            );
        if (!nonzero) throw Error(
            N.SeedNonzero,
            4,
            3307,
            Term.A(N.ZeroSeed)
        );
        while (index < words.Length) words[index++] = Term.I(0);
    }

    private static void Fill(Span<Term> words, BigInteger state, ulong mask)
    {
        for (int i = 0; i < words.Length; ++i)
        {
            var next = Word(state, mask);
            words[i] = new Integer(next.Value);
            state = next.State;
        }
    }

    private static (ulong Value, ulong State) Word(BigInteger input, ulong mask)
    {
        while (true)
        {
            var (z, state) = Split(input);
            if ((z & mask) != 0) return (z & mask, state);
            input = state;
        }
    }

    private static (ulong Value, ulong State) Split(BigInteger input)
    {
        unchecked
        {
            ulong state = (ulong)(input & ulong.MaxValue) + 0x9e3779b97f4a7c15UL;
            ulong first = (state ^ (state >> 30)) * 0xbf58476d1ce4e5b9UL;
            ulong second = (first ^ (first >> 27)) * 0x94d049bb133111ebUL;

            return (second ^ (second >> 31), state);
        }
    }

    private async ValueTask<Term> SeedWords(Term count, Term seed)
    {
        if (count is Integer number && number.Value.IsZero) return Nil.Value;
        var state = IntegerValue(seed);
        // Only integer zero matches the base clause. Negative and floating
        // counts continue recursively until interruption, without a result.
        if (count is FloatTerm || count is Integer n && n.Value.Sign < 0)
            return await ContinueUntilExit();
        var size = IntegerValue(count);
        if (size > int.MaxValue / IntPtr.Size)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        var words = new List<Term>();
        for (int i = 0; i < size; ++i)
        {
            if (i % Slice == 0) await context.BumpReductionsAsync(Slice);
            var word = Word(state, WordMask);
            words.Add(new Integer(word.Value));
            state = word.State;
        }

        return Cons.From(words);
    }

    private async ValueTask<Term> ContinueUntilExit()
    {
        while (true) await context.BumpReductionsAsync(Slice);
    }

    private static Term TripleSeed(string algorithm, Triple seed)
    {
        var (a, b, c) = seed;
        switch (algorithm)
        {
            case N.Exs64:
                var first = Xor64((a & uint.MaxValue) * PrimeA + 1).Value;
                var second = Xor64((b & uint.MaxValue) * PrimeB + 1).Value;
                var third = Xor64((c & uint.MaxValue) * PrimeC + 1).Value;

                return new Integer(first * second * third % (ulong.MaxValue - 1) + 1);
            case N.Exsp or N.ExsPlus or N.Exrop:
                var pair = AdvancePair((a * PrimeA + 1) & WordMask, (b * PrimeB + 1) & WordMask, algorithm == N.Exrop);

                return PairState(AdvancePair((c * PrimeC + 1) & WordMask, pair.Second, algorithm == N.Exrop));
            case N.Dummy:
                var x = Split(a).State;
                var y = Split(b ^ x).State;

                return new Integer(Split(c ^ y).Value & WordMask);
            case N.Exsss or N.Exro:
                var w0 = Word(a, WordMask);
                var w1 = Word(b ^ w0.State, WordMask);
                var w2 = Word(c ^ w1.State, WordMask);
                if (algorithm == N.Exsss) return new Cons(new Integer(w1.Value), new Integer(w2.Value));
                var values = new Term[RingSize];
                values[0] = new Integer(w0.Value);
                values[1] = new Integer(w1.Value);
                values[2] = new Integer(w2.Value);
                Fill(values.AsSpan(3), w2.State, WordMask);

                return Term.Tuple(Cons.From(values), Nil.Value);
            default:
                static BigInteger Pack(BigInteger value, int prime)
                    => ((value & Mask(PackedWidth)) + 1) * prime & Mask(PackedWidth);
                BigInteger raw = Pack(a, 2097131) << 43 | Pack(b, 2097133) << 22 | Pack(c, 2097143) << 1 | 1;
                Term ring = Nil.Value;
                for (int i = 0; i < RingSize; ++i)
                {
                    var result = Xor64(raw);
                    ring = new Cons(new Integer(result.Value), ring);
                    raw = result.State;
                }

                return Term.Tuple(ring, Nil.Value);
        }
    }
}
