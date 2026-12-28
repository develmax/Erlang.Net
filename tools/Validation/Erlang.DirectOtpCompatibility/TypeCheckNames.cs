internal static class TypeCheckNames
{
    internal const string Run = "--types";
    internal const string Ambient = "--types-ambient";
    internal const string Module = "beam_types";
    internal static readonly string[] RecordAtoms = ["f", "g"];
    internal const string Fingerprint = "69010E2D6153650FC9F7153A2063C2C0";
    internal const int From27 = 5;
    internal const int From26 = 6;
    internal const int MapperArity = 1;
    internal const int Modules = 1;
    internal const int Entries = 28;
    internal const int Cases = 3924;

    internal static bool Expected(string module, string[] dependencies)
        => module == Module && dependencies is ["erlang", "erts_internal", "lists", "maps", "ordsets"];
}
