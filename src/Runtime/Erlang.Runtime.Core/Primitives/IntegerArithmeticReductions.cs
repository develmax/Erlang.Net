using System.Numerics;

namespace Erlang;

// OTP-29.2.1, erl_arith.c. Charge the operand work, not the size of
// the normalized result or a CLR allocation. BumpBeamReductions clamps
// to the available slice without suspending a partially executed BIF.
// Keep pure term evaluation independent. Match-spec guards in particular
// run on a pseudo-process and do not spend the current actor's budget.
internal static class IntegerArithmeticReductions
{
    internal static Integer? Evaluate(
        ProcessContext context,
        string operation,
        IReadOnlyList<Term> arguments,
        bool instruction
    )
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context))
            return null;

        if (arguments is [Integer unary] && operation is ErlangOperators.Minus or ErlangOperators.BitwiseNot)
        {
            var number = unary.Value;
            if (!Small(number))
                Linear(context, Digits(number) + BoxedIntegerNames.HeaderWords
                    + (operation == ErlangOperators.BitwiseNot ? 1 : 0));

            return new Integer(operation == ErlangOperators.BitwiseNot ? ~number : -number);
        }
        if (arguments is [Integer left, Integer right] && operation is
            ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
            or ErlangOperators.IntegerDivide or ErlangOperators.Remainder
            or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight
            or ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor)
            return new IntegerOperands(left, right).Evaluate(operation, context, instruction);

        return null;
    }

    internal static void Binary(
        ProcessContext context,
        string operation,
        BigInteger left,
        BigInteger right,
        bool instruction
    )
    {
        if (operation is ErlangOperators.IntegerDivide or ErlangOperators.Remainder)
        {
            // The JIT computes the quotient even for rem. The exported
            // rem BIF handles all small pairs directly (lines 145-163).
            Division(
                context,
                left,
                right,
                instruction || operation == ErlangOperators.IntegerDivide
            );

            return;
        }
        if (operation is ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight)
        {
            Shift(
                context,
                left,
                right,
                operation == ErlangOperators.ShiftRight,
                instruction
            );

            return;
        }
        if (Small(left) && Small(right))
            return;
        if (operation == ErlangOperators.Multiply)
        {
            if (!(left.IsZero || right.IsZero || left.IsOne || right.IsOne))
                Quadratic(context, Digits(left), Digits(right));

            return;
        }
        if (operation == ErlangOperators.Plus && (left.IsZero || right.IsZero)
            || operation == ErlangOperators.Minus && right.IsZero)
            return;

        // mixed_minus charges sz (line 644). Addition and bit operations
        // charge the whole reservation including the header.
        int digits = Math.Max(Digits(left), Digits(right)) + 1;
        Linear(context, operation == ErlangOperators.Minus ? digits : digits + BoxedIntegerNames.HeaderWords);
    }

    internal static void MultiplyAdd(
        ProcessContext context,
        BigInteger left,
        BigInteger right,
        BigInteger increment,
        BigInteger product,
        BigInteger sum
    )
    {
        // emit_i_mul_add checks both intermediate and final overflow.
        // erts_mul_add converts small arguments to one digit, even 0 or 1.
        if (!(Small(left) && Small(right) && Small(increment) && Small(product) && Small(sum)))
            Quadratic(context, Digits(left), Digits(right));
    }

    internal static void Division(
        ProcessContext context,
        BigInteger dividend,
        BigInteger divisor,
        bool quotient
    )
    {
        if (divisor.IsZero)
            return;
        if (Small(dividend) && Small(divisor))
        {
            if (quotient && dividend == -(1L << BoxedIntegerNames.SmallMagnitudeBits) && divisor == -1)
                Quadratic(context, 1, 1);

            return;
        }
        if (BigInteger.Abs(dividend) <= BigInteger.Abs(divisor))
            return;
        int denominator = Digits(divisor);
        Quadratic(context, Digits(dividend) - denominator + 1, denominator);
    }

    private static void Shift(
        ProcessContext context,
        BigInteger number,
        BigInteger count,
        bool right,
        bool instruction
    )
    {
        if (number.IsZero || count.IsZero)
            return;

        // The C small shift checks count < SMALL_BITS-1. JIT bsl also
        // accepts a signed result exactly at MIN_SMALL.
        long shift = Small(count) ? (long)count : count.Sign * (1L << BoxedIntegerNames.SmallMagnitudeBits);
        if (right)
            shift = -shift;
        if (Small(number) && (shift < 0 ||
            ((instruction && !right) || shift < BoxedIntegerNames.SmallMagnitudeBits)
            && number.GetBitLength() + shift <= BoxedIntegerNames.SmallMagnitudeBits))
            return;

        // C integer division truncates towards zero. Shifting out every
        // digit uses a short scratch reservation (erl_arith.c:246-271).
        long digits = Digits(number) + shift / BoxedIntegerNames.DigitBits;
        if (digits <= 0)
            digits = IntegerArithmeticReductionNames.FullyShiftedDigits;
        if (digits <= BoxedIntegerNames.MaximumDigits + IntegerArithmeticReductionNames.ShiftSlack)
            Linear(context, (int)digits + 1 + BoxedIntegerNames.HeaderWords);
    }

    private static bool Small(BigInteger value)
        => value.GetBitLength() <= BoxedIntegerNames.SmallMagnitudeBits;

    private static int Digits(BigInteger value)
        => 1 + (int)((BigInteger.Abs(value).GetBitLength() - 1) / BoxedIntegerNames.DigitBits);

    private static void Quadratic(ProcessContext context, int left, int right)
        => Linear(context, (long)left * right);

    private static void Linear(ProcessContext context, long words)
        => context.BumpBeamReductions((int)Math.Min(
            ProcessSchedulingLimits.CooperativeSlice,
            words / IntegerArithmeticReductionNames.WordsPerReduction + 1
        ));
}
