namespace Erlang;

internal static class RuntimeNativePrimitiveNames
{
    internal const RuntimeNativePrimitives PersistentProvider = RuntimeNativePrimitives.PersistentTermCore;
    internal const string ForeignRegistry = "Native primitive registration requires this runtime's exact registry";
    internal const string Displaced = "Native primitive registration refuses an existing or displaced module owner";
    internal const string Missing = "The selected native primitive implementation is unavailable";
    internal static readonly (string Function, int Arity)[] PersistentSignatures =
    [
        (PersistentTermNativeNames.Get, 0),
        (PersistentTermNativeNames.Get, 1),
        (PersistentTermNativeNames.Get, 2),
        (PersistentTermNativeNames.Put, 2),
        (PersistentTermNativeNames.PutNew, 2),
        (PersistentTermNativeNames.Erase, 1),
        (PersistentTermNativeNames.Info, 0)
    ];
    internal static readonly (string Function, int Arity)[] EtsSignatures =
    [
        (RuntimeEtsFacetNames.New, 2),
        (RuntimeEtsFacetNames.Whereis, 1),
        (RuntimeEtsFacetNames.Insert, 2),
        (RuntimeEtsFacetNames.Lookup, 2),
        (RuntimeEtsFacetNames.Member, 2),
        (RuntimeEtsFacetNames.Delete, 1),
        (RuntimeEtsFacetNames.Delete, 2),
        (RuntimeEtsFacetNames.Select, 2),
        (RuntimeEtsLookupNames.Function, 3),
        (RuntimeEtsLookupNames.Function, 4),
        (RuntimeEtsMatchNames.Function, 2)
    ];
}
