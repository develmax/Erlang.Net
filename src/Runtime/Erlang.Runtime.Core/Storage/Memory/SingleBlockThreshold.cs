namespace Erlang;

internal sealed class SingleBlockThreshold
{
    // erts_alcu_try_set_dyn_param rejects smaller values for every active allocator.
    internal const ulong MinimumBytes = 4000;

    private ulong bytes;

    internal ulong Bytes
    {
        get => Volatile.Read(ref bytes);
        set => Volatile.Write(ref bytes, value);
    }
}
