using System.Numerics;

namespace Erlang;

internal sealed partial class ProcessTermFrame
{
    internal Integer DivideIntegerInto(
        int slot,
        Integer left,
        Integer right,
        bool keepRemainder
    ) => DivideOperandsInto(slot, new IntegerOperands(left, right), keepRemainder);

    internal Integer DivideOperandsInto(int slot, IntegerOperands operands, bool keepRemainder)
    {
        var pair = DivideIntegerRegisters(
            operands,
            keepRemainder ? null : slot,
            keepRemainder ? slot : null
        );

        return (keepRemainder ? pair.Remainder : pair.Quotient)!;
    }

    internal (Integer Quotient, Integer Remainder) DivideIntegerPair(Integer left, Integer right)
        => DivideOperandPair(new IntegerOperands(left, right));

    internal (Integer Quotient, Integer Remainder) DivideOperandPair(IntegerOperands operands)
    {
        var (quotient, remainder) = DivideIntegerRegisters(
            operands,
            Reserve(),
            Reserve()
        );

        return (quotient!, remainder!);
    }

    private (Integer? Quotient, Integer? Remainder) DivideIntegerRegisters(
        IntegerOperands operands,
        int? quotient,
        int? remainder
    )
    {
        // Read operands while their guest registers are live, before acquiring
        // this heap's lock. One or both can belong to a module literal domain.
        var dividend = operands.Left;
        var divisor = operands.Right;
        if (divisor.IsZero || BigInteger.Abs(dividend) <= BigInteger.Abs(divisor))
        {
            return (
                quotient is int q ? (Integer)AdoptGuestInto507(q, operands.Evaluate(ErlangOperators.IntegerDivide)) : null,
                remainder is int r ? (Integer)AdoptGuestInto507(r, operands.Evaluate(ErlangOperators.Remainder)) : null
            );
        }
        lock (owner.Gate)
        {
            if (quotient.HasValue) ValidateSlot(quotient.Value);
            if (remainder.HasValue) ValidateSlot(remainder.Value);
            ObjectDisposedException.ThrowIf(publicationsClosed553, this);
            var pair = owner.CreateIntegerDivision(
                dividend,
                divisor,
                quotient.HasValue,
                remainder.HasValue
            );
            if (quotient.HasValue) PublishRoot512(quotient.Value, pair.Quotient!);
            if (remainder.HasValue) PublishRoot512(remainder.Value, pair.Remainder!);

            return pair;
        }
    }

    internal Integer CreateArithmeticIntegerInto(int slot, BigInteger value)
    {
        lock (owner.Gate)
        {
            ValidateSlot(slot);
            ObjectDisposedException.ThrowIf(publicationsClosed553, this);
            var number = owner.CreateArithmeticInteger(value);
            PublishRoot512(slot, number);

            return number;
        }
    }
}
