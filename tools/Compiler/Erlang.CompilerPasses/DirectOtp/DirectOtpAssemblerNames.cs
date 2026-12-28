internal static class DirectOtpAssemblerNames
{
    internal const string GeneratedAnd = "and";
    internal const string GeneratedFail = "fail";
    internal const string Element = "element";
    internal const string ElementCall = "erlang:element/2";
    internal const string AndCall = "erlang:and/2";
    internal const string BinaryModule = "binary";
    internal const string Dialyzer = "dialyzer";
    internal const string NoImproperLists = "no_improper_lists";
    internal const string Literal = "literal";
    internal const string LiteralEntry = "literal/2";
    internal const string Size = "size";
    internal const string SourceMapSize = "maps:size/1";
    internal const string Utf8 = "utf8";
    internal const string AtomToBinary = "atom_to_binary";
    internal const string ByteSize = "byte_size";
    internal const int LambdaWords = 6;

    internal static bool Allowed(string key) => key is
        "beam_types:encode_ext/1" or "binary:match/2" or "erlang:atom_to_binary/2" or "erlang:byte_size/1"
        or "erlang:term_to_binary/2" or "gb_trees:empty/0" or "gb_trees:insert/3" or "gb_trees:lookup/2"
        or "gb_trees:to_list/1" or "lists:keysort/2" or "sofs:relative_product1/2" or "sofs:union/2";
}
