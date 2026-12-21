namespace Erlang;

internal enum OwnedMapHeaderKind
{
    FlatMap,
    FlatKeysTuple,
    HamtHead,
    HamtBitmap,
    HamtCollision,
    HamtLeafCons
}
