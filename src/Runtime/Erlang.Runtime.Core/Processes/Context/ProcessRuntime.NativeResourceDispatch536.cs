namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal NativeResourceDispatcherLease AcquireNativeResourceDispatcher536()
        => actorDispatcher.AcquireNativeResourceOwner536(this);
}
