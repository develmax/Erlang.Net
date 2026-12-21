namespace Erlang;

internal sealed class RuntimeNormalNativeActorScope : IDisposable
{
    internal static readonly RuntimeNormalNativeActorScope Instance = new();

    private RuntimeNormalNativeActorScope() { }

    public void Dispose() { }
}
