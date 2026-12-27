internal static class MapFoldNames
{
    internal const string Maps = "maps";
    internal const string ErlangModule = "erlang";
    internal const string Lists = "lists";
    internal const string Internal = "erts_internal";
    internal const string Fold = "fold";
    internal const int FoldArity = 3;
    internal const string Error = "exception";
    internal const string Value = "value";
    internal const string Managed = "Managed";
    internal const string Original = "Beam";
    internal const string Isolated = "Isolated";
    internal const string Image = "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/maps.beam";
    internal const string Digest = "DCDBAF8551AE63258BDA7BC1415C7DCD2D3310AAA9036A34BD09F24E90966454";
    internal const string EnvironmentPath = "PATH";
    internal const string BeamPattern = "*.beam";
    internal const string DllExtension = ".dll";
    internal const string Invalid = "Unexpected maps:fold/3 oracle data or callback.";
    internal const string Owner = "Unexpected maps:fold/3 backend, source owner or dependency.";
    internal const string Usage = "fold.etf Managed|Beam|Isolated";
    internal static readonly string[] Dependencies = [ErlangModule, Internal, Lists];
    internal static readonly string[] Excluded = ["Erlang.Runtime.Beam", "Erlang.Compiler", "Erlang.Runtime.Clr"];
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    internal static readonly HashSet<(string Module, string Name, int Arity)> Allowed =
    [
        (Maps, "put", 3),
        (Maps, "get", 2),
        (ErlangModule, "setelement", 3),
        (ErlangModule, "node", 0),
        (ErlangModule, "abs", 1)
    ];
    internal static readonly Dictionary<string, int> Counts = new(StringComparer.Ordinal)
    {
        ["bad_callback"] = 56,
        ["empty"] = 12,
        ["put"] = 8,
        ["bad_source"] = 15,
        ["bad_continuation"] = 3,
        ["callback_error"] = 8,
        ["setelement"] = 6
    };
}
