using System.Numerics;

namespace Erlang;

// A boxed .Value can materialize a BigInteger from process or literal
// storage. Read each operand at most once for billing and execution. A
// stack-only pair cannot outlive the synchronous instruction or its roots.
internal ref struct IntegerOperands(Integer first, Integer second)
{
    private BigInteger? leftValue;
    private BigInteger? rightValue;

    internal BigInteger Left => leftValue ??= first.Value;
    internal BigInteger Right => ReferenceEquals(first, second) ? Left : rightValue ??= second.Value;

    internal Integer Evaluate(string operation, ProcessContext? context = null, bool instruction = false)
    {
        // Keep operand reads in the original order on errors and aliases.
        if (operation is ErlangOperators.IntegerDivide or ErlangOperators.Remainder && Right.IsZero)
            throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        if (operation == ErlangOperators.Plus && Left.IsZero
            || operation == ErlangOperators.Multiply && Left.IsOne)
            return second;
        if ((operation is ErlangOperators.Plus or ErlangOperators.Minus) && Right.IsZero
            || operation == ErlangOperators.Multiply && Right.IsOne
            || operation == ErlangOperators.Remainder && BigInteger.Abs(Left) < BigInteger.Abs(Right))
            return first;

        if (context is not null)
            IntegerArithmeticReductions.Binary(
                context,
                operation,
                Left,
                Right,
                instruction
            );

        return operation switch
        {
            ErlangOperators.Plus => new Integer(Left + Right),
            ErlangOperators.Minus => new Integer(Left - Right),
            ErlangOperators.Multiply => new Integer(Left * Right),
            ErlangOperators.IntegerDivide => new Integer(Left / Right),
            ErlangOperators.Remainder => new Integer(Left % Right),
            ErlangOperators.BitwiseAnd => new Integer(Left & Right),
            ErlangOperators.BitwiseOr => new Integer(Left | Right),
            ErlangOperators.BitwiseXor => new Integer(Left ^ Right),
            ErlangOperators.ShiftLeft => Shift(Left, Right),
            ErlangOperators.ShiftRight => Shift(Left, -Right),
            _ => throw new ErlangException(ErlangErrorReasons.BadArithmetic)
        };
    }

    private static Integer Shift(BigInteger value, BigInteger count)
    {
        if (value.IsZero || count.IsZero)
            return new Integer(value);
        if (count.Sign < 0)
        {
            var magnitude = -count;
            if (magnitude >= value.GetBitLength())
                return Term.I(value.Sign < 0 ? -1 : 0);

            return new Integer(value >> (int)magnitude);
        }
        if (count > IntegerShiftLimits.MaximumResultBits || count + value.GetBitLength() > IntegerShiftLimits.MaximumResultBits)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);

        return new Integer(value << (int)count);
    }
}
