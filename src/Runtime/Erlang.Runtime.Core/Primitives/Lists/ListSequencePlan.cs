using System.Numerics;

namespace Erlang;

// OTP-29.2.1 lists.erl:478-480,532-542. Share the arithmetic and the
// existing length limit between portable and process-owned construction.
internal readonly record struct ListSequencePlan(
    Integer Last,
    BigInteger Step,
    int Count,
    bool UnitLoop
)
{
    internal static ListSequencePlan Create(Term first, Term last, Func<BigInteger, Integer>? box = null)
    {
        if (first is not Integer start || last is not Integer end ||
            Evaluate(
                start,
                ErlangOperators.Minus,
                new Integer(1),
                box
            ).Value > end.Value)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        var difference = Evaluate(
            end,
            ErlangOperators.Minus,
            start,
            box
        );

        return new(
            end,
            BigInteger.One,
            Length(difference.Value + 1),
            true
        );
    }

    internal static ListSequencePlan Create(
        Term first,
        Term last,
        Term increment,
        Func<BigInteger, Integer>? box = null,
        Func<Integer, Integer, Integer>? divide = null
    )
    {
        if (first is not Integer start || last is not Integer end || increment is not Integer step)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (step.Value.IsZero)
        {
            if (start.Value != end.Value)
                throw new ErlangException(ErlangErrorReasons.BadArgument);

            return new(
                start,
                BigInteger.Zero,
                1,
                false
            );
        }
        var previous = Evaluate(
            start,
            ErlangOperators.Minus,
            step,
            box
        );
        if (step.Value.Sign > 0 ? previous.Value > end.Value : previous.Value < end.Value)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        // Keep the source operation order. Intermediate boxed results occupy
        // real process fragments until collection, even when N is small.
        var difference = Evaluate(
            end,
            ErlangOperators.Minus,
            start,
            box
        );
        var span = Evaluate(
            difference,
            ErlangOperators.Plus,
            step,
            box
        );
        // A valid N fits a small integer. A boxed step can leave a boxed
        // remainder in the native division fragment even when N occupies no cells.
        int count = Length(divide is not null && !ProcessTermHeap.IsImmediateInteger559(step)
            ? divide(span, step).Value : span.Value / step.Value);
        var offset = Evaluate(
            step,
            ErlangOperators.Multiply,
            new Integer(count - 1),
            box
        );

        return new(
            Evaluate(
                offset,
                ErlangOperators.Plus,
                start,
                box
            ),
            step.Value,
            count,
            false
        );
    }

    private static Integer Evaluate(
        Integer left,
        string operation,
        Integer right,
        Func<BigInteger, Integer>? box
    )
    {
        var result = (Integer)CoreModules.Arithmetic(operation, left, right);
        if (box is null || ReferenceEquals(result, left) || ReferenceEquals(result, right)
            || ProcessTermHeap.IsImmediateInteger559(result))
            return result;

        return box(result.Value);
    }

    private static int Length(BigInteger count)
    {
        if (count > ListSequenceLimits.MaximumLength)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);

        return (int)count;
    }

    internal Term Portable()
    {
        if (Step.IsZero)
            return new Cons(Last, Nil.Value);
        Term result = Nil.Value;
        BigInteger value = Last.Value;
        for (int remaining = Count; remaining > 0; remaining--)
        {
            result = new Cons(new Integer(value), result);
            value -= Step;
        }

        return result;
    }
}
