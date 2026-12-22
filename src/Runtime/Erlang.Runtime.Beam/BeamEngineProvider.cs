namespace Erlang;

internal sealed class BeamEngineProvider : IBeamEngineProvider
{
    public BeamEngineBinding Bind() => new(BeamExecutionEngine.ExecuteCore, typeof(BeamRegisterState));
}
