namespace Erlang;

internal static class ManagedCollectorNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        if (owner is null || !owner.HasManagedCollectorProfile413
            || !ManagedCollectorNames.Signatures.Contains((module, function, arity)))
        {
            body = null!;

            return false;
        }
        body = new ManagedCollectorBinding(
            owner,
            module,
            function,
            arity
        ).Body;

        return true;
    }
}
