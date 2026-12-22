namespace Erlang;

internal static class BeamRegisterAccess
{
    internal static Term Read(BeamLinkedCode code, BeamRegisterState registers, BeamOperand operand) => operand.Kind switch
    {
        BeamOperandParameters.X => registers.Read((int)operand.Value),
        BeamOperandParameters.Y => registers.ReadY((int)operand.Value),
        _ => BeamConstant.Read(code, operand)
    };
}
