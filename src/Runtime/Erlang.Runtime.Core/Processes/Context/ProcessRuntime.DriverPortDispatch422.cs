namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal DriverDispatcherLease AcquireDriverDispatcher422() => actorDispatcher.AcquireDriverOwner422();

    internal Task DispatchDriverPort422(DriverDispatcherLease owner, Func<Task> callback)
        => actorDispatcher.DispatchDriverPort422(this, owner, callback);

    internal Task DispatchRegisteredPortTask(DriverDispatcherLease owner, Func<Task> callback)
        => actorDispatcher.DispatchDriverPort422(
            this,
            owner,
            callback,
            portTask: true
        );
}
