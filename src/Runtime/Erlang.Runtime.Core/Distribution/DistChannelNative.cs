namespace Erlang;

internal static class DistChannelNative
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
        if (owner is null || module != DistChannelNames.Module || function != DistChannelNames.Function || arity != DistChannelNames.Arity) return false;
        body = (caller, arguments) =>
        {
            if (!ReferenceEquals(caller.Runtime, owner) || arguments.Count != DistChannelNames.Arity) throw new InvalidOperationException(DistChannelNames.Foreign);

            return ValueTask.FromResult(owner.CreateDistChannel429(
                caller,
                arguments[0],
                arguments[1],
                arguments[2]
            ));
        };

        return true;
    }
}
