internal static class SsaCheckNames
{
    internal const string Run = "--ssa";
    internal const string Module = "beam_ssa";
    internal const string Bifs = "erl_bifs";
    internal const string Callback = "ssa_callback";
    internal const string Fingerprint = "629E24825543A41AD82FBB31BB00C69A";
    internal const string Definitions = "definitions";
    internal const string Uses = "uses";
    internal const string InstructionHelper = "fold_instrs_1";
    internal const string BlockHelper = "fold_blocks_1";
    internal const string BadLabels = "bad";
    internal const int DefinitionsIndex = 4;
    internal const int UsesIndex = 5;
    internal const int InstructionArity = 2;
    internal const int BlockArity = 3;
    internal const int BlockEntries = 3;
    internal const string FoldBlocks = "fold_blocks";
    internal const string FoldInstructions = "fold_instrs";
    internal const string MapFoldBlocks = "mapfold_blocks";
    internal const string MapFoldInstructions = "mapfold_instrs";
    internal const string FlatMapFoldInstructions = "flatmapfold_instrs";
    internal const string SplitBefore = "split_blocks_before";
    internal const string SplitAfter = "split_blocks_after";
    internal const string MakeTuple = "make_tuple";
    internal const string Take = "take";
    internal const string Ordsets = "ordsets";
    internal const string Insert = "add_element";
    internal const string TuplePredicate = "is_tuple";
    internal const string IntegerPredicate = "is_integer";
    internal const int Modules = 2;
    internal const int Entries = 39;
    internal const int Cases = 1190;

    internal static bool Expected(string module, string[] dependencies)
        => module == Bifs && dependencies.Length == 0 || module == Module && dependencies is
            [Bifs, DirectCheckNames.ErlangModule, "erts_internal", DirectCheckNames.Lists, CompilerCheckNames.Maps,
                Ordsets, "sets", AssemblerCheckNames.Relations];
}
