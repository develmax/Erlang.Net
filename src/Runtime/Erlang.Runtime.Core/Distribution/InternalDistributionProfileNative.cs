namespace Erlang;

internal static class InternalDistributionProfileNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (owner is null || module != InternalDistributionProfileNames.Module || function != InternalDistributionProfileNames.Function || arity != 0) return false;
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != 0) throw new InvalidOperationException(InternalDistributionProfileNames.Foreign);

            return ValueTask.FromResult(owner.DistributionProfile429(context));
        };

        return true;
    }
}
