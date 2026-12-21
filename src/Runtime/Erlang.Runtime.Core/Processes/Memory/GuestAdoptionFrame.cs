namespace Erlang;

internal sealed class GuestAdoptionFrame
{
    internal Term Source { get; }
    internal PreparedOwnedMap? MapPlan { get; }
    internal PreparedOwnedMapNode? NodePlan526 { get; }
    internal PreparedHamtBitmap? BitmapPlan785 { get; }
    internal PreparedHeapRecord? RecordPlan { get; }
    internal Term[] Children { get; }
    internal Term[] Built { get; }
    internal int Next { get; set; }

    internal GuestAdoptionFrame(Term source, PreparedMapGraph? maps)
    {
        Source = source;
        MapPlan = source is MapTerm map ? maps?.Find(map) : null;
        NodePlan526 = maps?.FindNode526(source);
        BitmapPlan785 = NodePlan526 is null ? maps?.FindBitmap785(source) : null;
        RecordPlan = source is NativeRecordTerm record ? maps?.FindRecord(record) : null;
        Children = RecordPlan is { } recordPlan ? recordPlan.Children
            : NodePlan526 is { } nodePlan ? nodePlan.Children526()
            : BitmapPlan785 is { } bitmapPlan ? bitmapPlan.Children
            : MapPlan is { } plan ? plan.Children.ToArray() : source switch
            {
                Cons cons => [cons.Head, cons.Tail],
                TupleTerm tuple => tuple.Items.ToArray(),
                BitString { ResourceSliceOrigin577: { } origin } => [origin],
                _ => []
            };
        Built = new Term[Children.Length];
    }
}
