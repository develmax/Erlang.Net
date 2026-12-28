using P = Erlang.BeamOperandParameters;
using T = Erlang.BeamTryParameters;

namespace Erlang;

// With beam_debug_info, OTP can package the three try_case registers in
// a temporary tuple and immediately unpack them. The saved trace must
// retain its own register kind until build_stacktrace or raise.
internal readonly record struct BeamExceptionProjection(
    BeamOperand ClassTarget,
    BeamOperand ReasonTarget,
    BeamOperand TraceTarget,
    int Next
)
{
    private const int Width = 3;
    private const int HeapWords = Width + 1;
    private const int Prefix = 2;
    private const int FirstElement = 3;
    private const int Length = FirstElement + Width;
    private static readonly BeamOperand exceptionClass = new(P.X, T.CaughtClassRegister);
    private static readonly BeamOperand reason = new(P.X, T.ReasonRegister);
    private static readonly BeamOperand saved = new(P.X, T.SavedTraceRegister);

    internal static BeamOperand Source(int index) => index switch
    {
        T.CaughtClassRegister => exceptionClass,
        T.ReasonRegister => reason,
        T.SavedTraceRegister => saved,
        _ => throw new InvalidDataException(BeamOnLoadDiagnostics.Frame)
    };

    // No label, call, branch into the middle or consumer of the temporary
    // tuple is allowed. Both tests are certain to succeed. The first two
    // destinations are checked against the actual Y frame by the validator.
    internal static BeamExceptionProjection? Match(BeamLinkedCode code, BeamLinkedFunction function, int pc)
    {
        if (pc < function.FirstInstructionIndex + Prefix || pc > function.EndInstructionIndex - Length)
            return null;
        var instructions = code.Instructions;
        BeamInstruction tuple = instructions[pc];
        if (tuple.Definition.Name != BeamLinkNames.PutTuple
            || tuple.Operands is not [var dest, var count, var first, var second, var third]
            || dest != exceptionClass || count.Kind != P.Count || count.Value != Width
            || first != exceptionClass || second != reason || third != saved)
            return null;
        BeamInstruction heap = instructions[pc - 1];
        if (instructions[pc - Prefix].Definition.Name != BeamTryNames.Case
            || heap.Definition.Name != BeamLinkNames.HeapTest
            || heap.Operands is not [var words, var live] || words.Kind != P.Unsigned || words.Value != HeapWords
            || live.Kind != P.Unsigned || live.Value != Width)
            return null;
        BeamInstruction check = instructions[pc + 1];
        BeamInstruction arity = instructions[pc + 2];
        if (check.Definition.Name != BeamGeneralOpcodeNames.TupleTest || check.Operands is not [var fail, var value]
            || fail.Kind != P.Label || value != dest || arity.Definition.Name != BeamGeneralOpcodeNames.TupleArity
            || arity.Operands is not [var reject, var tested, var size] || reject != fail || tested != dest
            || size.Kind != P.Unsigned || size.Value != Width)
            return null;

        BeamOperand? Element(int index)
        {
            BeamInstruction get = instructions[pc + FirstElement + index];

            return get.Definition.Name == BeamOnLoadNames.TupleElement
                && get.Operands is [var input, var slot, var target] && input == dest
                && slot.Kind == P.Unsigned && slot.Value == index
                ? target
                : null;
        }

        if (Element(T.CaughtClassRegister) is not { Kind: P.Y, TypeIndex: null } classTarget
            || Element(T.ReasonRegister) is not { Kind: P.Y, TypeIndex: null } reasonTarget
            || classTarget == reasonTarget || Element(T.SavedTraceRegister) != dest)
            return null;

        return new BeamExceptionProjection(
            classTarget,
            reasonTarget,
            dest,
            pc + Length
        );
    }
}
