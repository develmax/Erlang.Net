namespace Erlang;

internal sealed partial class HamtViewNode
{
    private readonly OwnedMapHamtView? owned517;

    internal bool MatchesOwnedPayload302(ProcessTermHeap owner, ProcessTermSequence payload)
        => owned517?.MatchesOwnedPayload302(owner, payload) == true;

    internal HamtViewNode(OwnedMapHamtView owned)
    {
        owned517 = owned;
        children = Array.Empty<HamtViewNode>();
    }
}
