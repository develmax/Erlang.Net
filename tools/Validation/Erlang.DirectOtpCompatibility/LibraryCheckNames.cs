using static LinkedCheckNames;

internal static class LibraryCheckNames
{
    internal const string Run = "--library";
    internal const int Modules = 11;
    internal const int Entries = 38;
    internal const int Cases = 6257;
    internal const string Asn = "asn1ct_eval_ext";
    internal const string Core = "cerl";
    internal const string Inets = "inets";
    internal const string InetsSupervisor = "inets_sup";
    internal const string DtlsSupervisor = "dtls_listener_sup";
    internal const string Listener = "listener";
    internal const string RegisterListener = "register_listener";
    internal const string LookupListener = "lookup_listener";
    internal const string Current = "current";
    internal const string Dead = "dead";
    internal const string Stale = "stale";
    internal const string Absent = "absent";
    internal static readonly string[] CoreDependencies = [DirectCheckNames.ErlangModule, DirectCheckNames.Lists];
    internal static readonly string[] MapImports = ["erts_internal", "maps"];

    internal static readonly (string Name, int Arity)[] Externals =
    [
        ("abs", 1),
        ("append_element", 2),
        ("max", 2),
        ("min", 2),
        ("tuple_size", 1),
        ("tuple_to_list", 1)
    ];
    internal const int UniqueShift = 5;
    internal const int ExpectedExternalCount = 6;
    internal const int ExpectedLocalCount = 5;
    internal static readonly (string Module, int Index, int Arity, int Free, string Unique)[] ExpectedFunctions =
    [
        ("core_lib", 9, 1, 1, "C6A76F50B487D68AC81D0F6A8E72C234"),
        ("eunit_autoexport", 0, 2, 3, "4C2EBC6011DFF011FCB2D5778674F9DD"),
        ("eunit_striptests", 0, 2, 0, "0A854A6133D4491C6537F6B1AEDB8C37"),
        ("reltool_fgraph", 0, 1, 1, "9219746BC7EFFBC64E7D5FFF97084EEA"),
        ("reltool_fgraph", 1, 1, 1, "9219746BC7EFFBC64E7D5FFF97084EEA")
    ];

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        Asn => dependencies is [],
        "beam_bounds" or "xmerl_sax_old_dom" or "xmerl_sax_simple_dom" => dependencies is ["erlang", "lists"],
        "core_lib" => dependencies is [Core, "lists"],
        "sys_core_fold_lists" => dependencies is [Core],
        "eunit_autoexport" => dependencies is ["erl_anno", "erlang", "lists", "proplists", "sets"],
        "eunit_striptests" => dependencies is ["erlang", "lists", "proplists", "sets"],
        "reltool_fgraph" => dependencies is ["erlang", "lists", "math"],
        DtlsSupervisor => dependencies is ["erlang", ControlCheckNames.Ets, Supervisor],
        InetsSupervisor => dependencies is [ServerCheckNames.Application, "erlang", Supervisor],
        _ => false
    };
}
