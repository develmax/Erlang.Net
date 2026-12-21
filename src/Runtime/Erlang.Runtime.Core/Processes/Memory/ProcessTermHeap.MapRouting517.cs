namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal PreparedMapGraph PrepareMapGraph517(Term source, bool preserveLocal)
        => PreparedMapGraph.Capture(
            this,
            runtime,
            source,
            preserveLocal
        );

    internal bool IsLocalMapForPreparation517(MapTerm map)
    {
        lock (Gate)
            return IsAuthenticatedLiteral801(map) || IsOwnedLocal(map);
    }

    internal static IEnumerable<Term> DirectConstructionChildren517(Term value) => value switch
    {
        MapTerm { OwnedMapPayload: { } payload } => payload.RootPayload,
        HamtBitmapTerm bitmap => bitmap.Children,
        Cons cons => new[] { cons.Head, cons.Tail },
        TupleTerm tuple => tuple.Items,
        FunctionTerm function => function.Environment,
        NativeRecordTerm { OwnedRecordStorage: { } storage } record => new Term[] { storage.ReadRecordDefinition() }.Concat(record.Values),
        NativeRecordTerm record => record.Values,
        _ => Array.Empty<Term>()
    };
}
