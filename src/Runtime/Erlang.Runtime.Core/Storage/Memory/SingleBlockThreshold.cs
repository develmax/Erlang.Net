namespace Erlang;

internal static class SingleBlockThreshold
{
    // erts_alcu_try_set_dyn_param rejects smaller values for every active allocator.
    internal const ulong MinimumBytes = 4000;
}
