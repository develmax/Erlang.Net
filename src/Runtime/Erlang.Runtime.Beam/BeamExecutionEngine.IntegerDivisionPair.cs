namespace Erlang;

internal static partial class BeamExecutionEngine
{
    // OTP-29.2.1 jit/{x86,arm}/ops.tab also accepts a single line
    // instruction. The second operation must still read both original
    // registers. The first operation handles any exceptional exit.
    private static int DivisionPartner(
        BeamLinkedCode code,
        BeamLinkedFunction function,
        int next,
        string operation,
        out string? companion
    )
    {
        companion = null;
        int candidate = next;
        if (candidate < function.EndInstructionIndex && code.Instructions[candidate].Definition.Name == BeamLinkNames.Line)
            candidate++;
        if (candidate >= function.EndInstructionIndex)
            return -1;
        var second = code.Instructions[candidate];
        if (second.Definition.Name != BeamLinkNames.GuardBif
            || code.Instructions[next - 1].Operands is not [_, _, _, var left, var right, var firstResult]
            || second.Operands is not [_, _, var import, var otherLeft, var otherRight, _]
            || !SameOperand(left, otherLeft) || !SameOperand(right, otherRight)
            || SameOperand(left, firstResult) || SameOperand(right, firstResult))
            return -1;
        string expected = operation == ErlangOperators.IntegerDivide ? ErlangOperators.Remainder : ErlangOperators.IntegerDivide;
        if (BeamRegisterValidation.GcBinaryImport815(code, (int)import.Value).Function != expected)
            return -1;
        companion = expected;

        return candidate;
    }

    private static bool TryPublishDivisionPair(
        ProcessContext context,
        BeamRegisterState registers,
        Integer dividend,
        Integer divisor,
        bool remainderFirst,
        BeamOperand first,
        BeamOperand second
    )
    {
        var operands = new IntegerOperands(dividend, divisor);
        if (operands.Right.IsZero)
            return false;
        context.Cancellation.ThrowIfCancellationRequested();
        context.Runtime.ThrowIfHalted();
        if (context.BinaryCollectionPending)
            context.Runtime.CheckBinaryHeap(context);
        IntegerArithmeticReductions.Division(
            context,
            operands.Left,
            operands.Right,
            quotient: true
        );
        using var frame = context.TermHeap506.Enter();
        var (quotient, remainder) = frame.DivideOperandPair(operands);
        context.Runtime.ThrowIfHalted();
        // As in emit_i_{div_rem,rem_div}, write both destinations in
        // source order, even if the second reuses an input or output.
        registers.WriteSlot(first, BeamRegisterSlot.FromTerm(remainderFirst ? remainder : quotient));
        registers.WriteSlot(second, BeamRegisterSlot.FromTerm(remainderFirst ? quotient : remainder));

        return true;
    }
}
