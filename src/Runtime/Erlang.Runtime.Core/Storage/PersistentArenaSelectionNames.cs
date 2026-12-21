namespace Erlang;

internal static class PersistentArenaSelectionNames
{
    internal const int KindOffset = 0;
    internal const int LengthOffset = sizeof(int);
    internal const int ChildrenOffset = 2 * sizeof(int);
    internal const int ExternalRootOffset = 3 * sizeof(int);
    internal const int PairArity = 2;
    internal const int ValueIndex = 1;
}
