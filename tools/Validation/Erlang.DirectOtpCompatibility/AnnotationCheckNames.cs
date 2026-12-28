internal static class AnnotationCheckNames
{
    internal const string Run = "--annotations";
    internal const string Module = "erl_anno";
    internal const int Modules = 1;
    internal const int Entries = 19;
    internal const int Cases = 4242;

    internal const string RunSuite = "--annotation-suite";
    internal const string Suite = "erl_anno_SUITE";
    internal const string Capture = "annotations.etf";
    internal const string Extension = ".beam";
    internal const string Stdlib = "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp";
    internal const string Dictionary = "dict";
    internal const string Internal = "erl_internal";
    internal const string Bits = "erl_bits";
    internal const string Lists = DirectCheckNames.Lists;
    internal const string Maps = "maps";
    internal const string Proplists = "proplists";
    internal const string Unicode = "unicode";
    internal const string UnicodeUtil = "unicode_util";
    internal const string Preprocessor = "epp";
    internal const string Parser = "erl_parse";
    internal const string Evaluator = "eval_bits";
    internal const string Formatter = "io_lib";
    internal const string Erlang = DirectCheckNames.ErlangModule;
    internal const string AnnotationDigest = "10A4ABA835D064318C70287ABDED31EC09309F7B30B3B19232E328A7012F2F82";
    internal static readonly string[] Functions =
    [
        "new", "is_anno", "generated", "end_location", "file", "line", "location", "record", "text", "bad",
        "parse_abstract", "mapfold_anno"
    ];

    // Registry import sets for the unmodified suite and its parser helpers.
    // These grant no automatic loading. Only the selected and pinned images run.
    internal static readonly (string Name, string Digest, string[] Dependencies)[] Images =
    [
        (
            Suite,
            "BD7EAC391A9DB81DA0F2160449B9F11D36849C4BF3DD9F949559760481796F4E",
            [Dictionary, Module, Parser, Erlang, "io", Lists]
        ),
        (
            Preprocessor,
            "5DBA7F8AFFDC9FE14A549383B20F658AB59575426E2ABCA94D19062F7C505616",
            ["code", Module, "erl_eval", "erl_features", "erl_lint", Parser, "erl_scan", Erlang, "erts_internal",
                "file", "filename", "io", Formatter, Lists, Maps, "os", Proplists, "string", Unicode]
        ),
        (
            Formatter,
            "09E8E663D41D1D882529E56A1E20858C4D8CD7421B0362FC2119D32EB81A7D03",
            ["code", Preprocessor, "erl_scan", Erlang, "io", "io_lib_format", "io_lib_fread", "io_lib_pretty",
                Lists, Maps, "records", "string", Unicode]
        ),
        (
            Evaluator,
            "B8C6F4039287827BBAAC4A9D0D80DE1016D21FEAA24E880AEE77A9AE48060641",
            [Bits, "erl_eval", Erlang, Lists]
        ),
        (
            Parser,
            "59806B5CF03EE36BE9425B4065A723CBE86B64B4C315E5FB5E9B94C4F9095584",
            [Preprocessor, Module, Internal, "erl_scan", Erlang, Evaluator, Formatter, Lists, Maps, Proplists, Unicode]
        )
    ];

    internal static bool Expected(string module, string[] dependencies)
        => module == Module && dependencies is [DirectCheckNames.ErlangModule, DirectCheckNames.Lists];
}
