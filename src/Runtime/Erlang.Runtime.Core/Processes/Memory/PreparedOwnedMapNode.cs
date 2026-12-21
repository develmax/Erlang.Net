namespace Erlang;

internal sealed class PreparedOwnedMapNode(PreparedOwnedMap owner, int index)
{
    internal PreparedOwnedMap Owner { get; } = owner;
    internal int Index { get; } = index;
    internal Term Source => Owner.SourceNodeTerms526[Index]
        ?? throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape);
    internal OwnedMapNodePlan Shape => Owner.Nodes[Index];
    internal int PairCount => Owner.NodePairCounts526[Index];

    internal Term[] Children526() => Source switch
    {
        Cons cons => [cons.Head, cons.Tail],
        TupleTerm tuple => tuple.Items.ToArray(),
        HamtBitmapTerm bitmap => bitmap.Children.ToArray(),
        _ => throw new InvalidOperationException(OwnedMapPayloadNames.InvalidShape)
    };

    internal OwnedMapHeaderKind Kind => Shape.Row >= 0 ? OwnedMapHeaderKind.HamtLeafCons
        : Shape.Collision ? OwnedMapHeaderKind.HamtCollision : OwnedMapHeaderKind.HamtBitmap;
}
