using System.Numerics;
using static Erlang.BeamRegisterAccess;

namespace Erlang;

internal static partial class BeamExecutionEngine
{
    // OTP-29.2.1, jit/{x86,arm}/ops.tab, i_mul_add. The result is fresh
    // even for (0 * B) + Literal. A product used twice stays independent.
    private static BeamOperand? IncrementSource(
        BeamLinkedCode code,
        BeamLinkedFunction function,
        int next,
        out bool productLast
    )
    {
        productLast = false;
        if (next >= function.EndInstructionIndex)
            return null;
        var addition = code.Instructions[next];
        if (addition.Definition.Name != BeamLinkNames.GuardBif
            || code.Instructions[next - 1].Operands is not [var failure, _, _, _, _, var destination]
            || addition.Operands is not [var otherFailure, _, var import, var first, var second, var sum]
            || !SameOperand(destination, sum) || !SameOperand(failure, otherFailure)
            || SameOperand(first, second)
            || BeamRegisterValidation.GcBinaryImport815(code, (int)import.Value).Function != ErlangOperators.Plus)
            return null;
        productLast = SameOperand(destination, second);

        return productLast ? first : SameOperand(destination, first) ? second : null;
    }

    private static bool TryIntegerMultiplyAdd(
        ProcessContext context,
        BeamRegisterState registers,
        BeamOperand destination,
        Integer factor,
        Integer multiplier,
        Integer increment
    )
    {
        context.Cancellation.ThrowIfCancellationRequested();
        context.Runtime.ThrowIfHalted();
        var left = factor.Value;
        var right = multiplier.Value;
        var extra = increment.Value;
        // As in the ordinary owned-call bridge, take pending binary
        // collections before arithmetic while all inputs are rooted.
        if (context.BinaryCollectionPending)
            context.Runtime.CheckBinaryHeap(context);
        // big.c:3854-3877 normalizes only after adding the third operand.
        // A product one bit over the limit can still cancel. Avoid repeating
        // a large multiplication if even its minimum magnitude is twice
        // the first invalid value. Ordinary dispatch owns error frames.
        int limit = BoxedIntegerNames.DigitBits * BoxedIntegerNames.MaximumDigits;
        long minimumExponent = BigInteger.Abs(left).GetBitLength() + BigInteger.Abs(right).GetBitLength() - 2;
        if (minimumExponent > limit)
            return false;
        var product = left * right;
        var value = product + extra;
        if (BigInteger.Abs(value).GetBitLength() > limit)
            return false;
        IntegerArithmeticReductions.MultiplyAdd(
            context,
            left,
            right,
            extra,
            product,
            value
        );

        // JIT i_mul_add does not dispatch either exported BIF. Trace and
        // save_calls see subsequent explicit calls, not these instructions.
        // Never borrow an invocation's transient slot. Keep the result rooted
        // while normal X/Y publication replaces a possibly aliased input.
        using var frame = context.TermHeap506.Enter();
        var result = frame.CreateArithmeticIntegerInto(frame.Reserve(), value);
        context.Runtime.ThrowIfHalted();
        registers.WriteSlot(destination, BeamRegisterSlot.FromTerm(result));

        return true;
    }

    // predicates.tab:203-231 compares register numbers without type indices.
    private static bool SameOperand(BeamOperand left, BeamOperand right)
        => left.Kind == right.Kind && left.Value == right.Value;
}
