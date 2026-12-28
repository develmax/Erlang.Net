internal static class SharingCheckNames
{
    internal const string Run = "--sharing";
    internal const string Module = "beam_ssa_ss";
    internal const string Fingerprint = "4AEF601E6A3783D0E03CBAEEB0F497C0";
    internal const int Embed = 0;
    internal const int Phi = 4;
    internal const int SetCall = 7;
    internal const int InitElements = 8;
    internal const int ListArity = 2;
    internal const int MapArity = 3;
    internal const string Variable = "b_var";
    internal const string Maps = "maps";
    internal const string MapFold = "fold";
    internal const string ListFold = "foldl_1";
    internal const string New = "new";
    internal const string SetResult = "set_call_result";
    internal const string EmbedIn = "embed_in";
    internal const string MakePhi = "phi";
    internal const int MapErrors = 5;
    internal const int ListErrors = 1;
    internal const int Modules = 2;
    internal const int Entries = 82;
    internal const int Cases = 2089;

    internal static bool Expected(string module, string[] dependencies)
        => module == CompilerCheckNames.Graph && CompilerCheckNames.Expected(module, dependencies)
            || module == Module && dependencies is
                [DirectCheckNames.ErlangModule, CompilerCheckNames.Graph, DirectCheckNames.Lists, Maps, "ordsets", "sets"];
}
