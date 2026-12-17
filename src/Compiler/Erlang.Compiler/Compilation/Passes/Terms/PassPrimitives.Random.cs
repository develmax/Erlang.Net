using System.Numerics;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    /// <summary>OTP rand:exsp_seed/1 and exsp_next/1 for rec_env's deterministic fresh names.</summary>
    internal sealed class PassRandom
    {
        private const int WordBits = 58;
        private const long Mask = (1L << WordBits) - 1;
        private const long FirstMultiplier = 4294967197;
        private const long SecondMultiplier = 4294967231;
        private const long ThirdMultiplier = 4294967279;
        private const int LeftShift = 24;
        private const int FirstRightShift = 11;
        private const int SecondRightShift = 41;
        private long first;
        private long second;
        private bool seeded;

        private long NextValue()
        {
            long mixed = first ^ ((first << LeftShift) & Mask);
            long next = mixed ^ second ^ (mixed >> FirstRightShift) ^ (second >> SecondRightShift);
            first = second;
            second = next;

            return (first + second) & Mask;
        }

        public object Seed(object seed)
        {
            first = (long)((Big(Element(seed, 1)) * FirstMultiplier + 1) & Mask);
            second = (long)((Big(Element(seed, 2)) * SecondMultiplier + 1) & Mask);
            NextValue();
            first = (long)((Big(Element(seed, 3)) * ThirdMultiplier + 1) & Mask);
            NextValue();
            seeded = true;

            return Export();
        }

        public object Uniform(long range)
        {
            if (!seeded || range < 1 || range > Mask)
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            return NextValue() % range + 1;
        }

        public object Export() => seeded ? new object[]
        {
            "exsplus",
            new Link(first, second)
        }

        : "undefined";
    }
}
