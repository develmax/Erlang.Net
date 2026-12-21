namespace Erlang;

internal static class BeamfileChunkNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        if (owner is null || module != BeamfileNativeNames.Module
            || function != BeamfileNativeNames.Chunk || arity != BeamfileNativeNames.Arity)
        {
            body = null!;

            return false;
        }
        body = (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || arguments.Count != BeamfileNativeNames.Arity)
                throw new InvalidOperationException(BeamfileNativeNames.Foreign);
            owner.RequireBeamfileActor418(context);

            return ValueTask.FromResult(BeamfileChunkReader.Read(arguments[0], arguments[1], context.Cancellation));
        };

        return true;
    }
}
