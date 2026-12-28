internal static class CallTypeCheckNames
{
    internal const string Run = "--call-types";
    internal const string Module = "beam_call_types";
    internal const string Types = "types";
    internal const string Predicate = "is_boolean";
    internal const string AnyLoop = "any_1";
    internal const string AtomType = "t_atom";
    internal const string FirstAtom = "a";
    internal const string Broken = "broken";
    internal const string Bounds = "beam_bounds";
    internal const int Modules = 4;
    internal const int Entries = 39;
    internal const int Cases = 4790;

    internal static bool Expected(string module, string[] dependencies)
        => module switch
        {
            Module => dependencies is [Bounds, TypeCheckNames.Module, SsaCheckNames.Bifs,
                "erl_internal", DirectCheckNames.ErlangModule, DirectCheckNames.Lists],
            Bounds => LibraryCheckNames.Expected(module, dependencies),
            SsaCheckNames.Bifs => dependencies.Length == 0,
            _ => TypeCheckNames.Expected(module, dependencies)
        };
}
