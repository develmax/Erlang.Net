namespace Erlang;

internal sealed class EtsKeyGroupBuilder(Term key, ulong hash)
{
    internal Term Key { get; } = key;
    internal ulong Hash { get; } = hash;
    internal List<RuntimeEtsObjectSlot> Rows { get; } = new();
}
