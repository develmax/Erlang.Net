namespace Erlang;

internal sealed class EtsIndexChange(EtsPrimaryIndex index, RuntimeEtsStoredObject[] retired)
{
    internal EtsPrimaryIndex Index { get; } = index;
    internal RuntimeEtsStoredObject[] Retired { get; } = retired;
}
