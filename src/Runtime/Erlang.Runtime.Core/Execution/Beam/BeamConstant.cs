namespace Erlang;

internal static class BeamConstant
{
    internal static Term Read(BeamLinkedCode code, BeamOperand operand) => operand.Kind switch
    {
        BeamOperandParameters.Integer => code.IntegerConstant(operand.Value),
        BeamOperandParameters.Atom => Term.A(code.Structure.Atoms[(int)operand.Value]!),
        BeamOperandParameters.Nil => Nil.Value,
        BeamOperandParameters.LiteralValue => code.Structure.Literals[(int)operand.Value],
        _ => throw new NotSupportedException(BeamRegisterNames.Unsupported)
    };
}
