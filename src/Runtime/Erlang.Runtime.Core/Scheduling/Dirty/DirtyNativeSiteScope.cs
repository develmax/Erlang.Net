namespace Erlang;

internal sealed class DirtyNativeSiteScope(ProcessContext owner, BeamNativeCallSite? previous) : IDisposable
{
    public void Dispose() => owner.RestoreNativeCallSite419(previous);
}
