namespace Erlang.Tests;

internal static class BeamTestTypes
{
    internal static Type Resolve(string name)
        => typeof(ProcessRuntime).Assembly.GetType(name)
            ?? typeof(BeamFile).Assembly.GetType(name)
            ?? typeof(BeamRegisterState).Assembly.GetType(name, throwOnError: true)!;
}
