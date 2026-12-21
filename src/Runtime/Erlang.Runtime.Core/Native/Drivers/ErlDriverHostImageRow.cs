namespace Erlang;

internal sealed class ErlDriverHostImageRow
{
    internal ErlDriverHostImageRow(ulong identity) => Identity = identity;

    internal ulong Identity { get; }
    internal ErlDriverImage? Image { get; set; }
    internal bool Published { get; set; }
}
