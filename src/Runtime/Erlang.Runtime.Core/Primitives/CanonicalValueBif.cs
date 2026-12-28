namespace Erlang;

internal sealed class CanonicalValueBif
{
    private readonly Func<ProcessContext, IReadOnlyList<Term>, Term> evaluate;
    private readonly string operation;

    internal CanonicalValueBif(Func<ProcessContext, IReadOnlyList<Term>, Term> evaluate, string operation)
    {
        this.evaluate = evaluate;
        this.operation = operation;
        Body = (context, arguments) => Invoke(context, arguments, false);
        Instruction = (context, arguments) => Invoke(context, arguments, true);
    }

    internal ErlangFunction Body { get; }
    internal ErlangFunction Instruction { get; }

    private ValueTask<Term> Invoke(ProcessContext context, IReadOnlyList<Term> arguments, bool instruction)
    {
        OwnedTermInvocation? invocation = context.CurrentOwned506;
        if (invocation?.BindingKind507 != OwnedBindingKind.LocalValueBif354)
            return ValueTask.FromResult(Evaluate());
        if (invocation.IsDisposed || !invocation.CanBorrow507 || !invocation.OwnsContext507(context)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context))
            throw new InvalidOperationException(OwnedBoundaryNames.PublicationChanged);

        if (operation is ErlangOperators.IntegerDivide or ErlangOperators.Remainder &&
            arguments is [Integer dividend, Integer divisor])
        {
            RequireOperands();
            var operands = new IntegerOperands(dividend, divisor);
            IntegerArithmeticReductions.Division(
                context,
                operands.Left,
                operands.Right,
                instruction || operation == ErlangOperators.IntegerDivide
            );

            return ValueTask.FromResult<Term>(invocation.Frame.DivideOperandsInto(
                invocation.ResultSlot507,
                operands,
                operation == ErlangOperators.Remainder
            ));
        }

        Term value = Evaluate();
        // Return actual input aliases unchanged. Only a fresh boxed result of
        // the selected integer operations belongs in a new arithmetic fragment.
        if (operation is ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
            or ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor
            && arguments is [Integer left, Integer right] && value is Integer result
            && !ReferenceEquals(value, left) && !ReferenceEquals(value, right)
            && !ProcessTermHeap.IsImmediateInteger559(result))
        {
            RequireOperands();
            value = invocation.Frame.CreateArithmeticIntegerInto(invocation.ResultSlot507, result.Value);
        }
        else
            value = invocation.Frame.AdoptGuestInto507(invocation.ResultSlot507, value);

        return ValueTask.FromResult(value);

        Term Evaluate() => IntegerArithmeticReductions.Evaluate(
            context,
            operation,
            arguments,
            instruction
        )
            ?? evaluate(context, arguments);

        void RequireOperands()
        {
            if (!ReferenceEquals(invocation, OwnedTermInvocation.Active) || !ReferenceEquals(arguments, invocation.Arguments))
                throw new InvalidOperationException(OwnedBoundaryNames.PublicationChanged);
        }
    }
}
