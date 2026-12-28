using K = DirectOtpCompilerNames;

internal static class DirectOtpAssemblerFixtures
{
    private const string AtomBinary = "erlang:atom_to_binary/2";
    private const string ClosedRecord = "-record(counter,{high}).\nrun(D) when D#counter.high >= D -> high; run(_) -> low.";
    private const string AtomPair = "run(X) -> [begin B = atom_to_binary(A,utf8), [byte_size(B),B] end || A <:- X].";
    private const string ByteSize = "erlang:byte_size/1";
    private const string Encode = "beam_types:encode_ext/1";
    private const string Match = "binary:match/2";
    private const string Table = "gb_trees:to_list/1";
    private const string Header = "run(X) -> <<(byte_size(X)):32>>.";
    private const string Size = "run(X) -> maps:size(X).";
    private const string Find = "run({B,P}) -> binary:match(B,P).";
    private const string AsList = "run(T) -> gb_trees:to_list(T).";
    private const string AsType = "run(T) -> beam_types:encode_ext(T).";
    private const string Serialize = "run(X) -> term_to_binary(X,[{minor_version,2},deterministic]).";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        ("run({A,B,C,D,E,F}) -> <<A:32,B:32,C:32,D:32,E:32,F:32>>.", []),
        (ClosedRecord, []),
        (AtomPair, [AtomBinary,ByteSize]),
        (Header, [ByteSize]),
        (Size, [K.MapSizeCall]),
        (Find, [Match]),
        (AsList, [Table]),
        (Serialize, ["erlang:term_to_binary/2"]),
        ("run(A) -> atom_to_binary(A,utf8).", ["erlang:atom_to_binary/2"]),
        ("run(X) when X < 0.0 -> neg; run(_) -> other.", []),
        ("run(X) -> if X > 0.0; X < 0.0 -> nonzero; true -> zero end.", [])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        ("run(A) -> <<A:32,A:32,A:32,A:32,A:32>>.", []),
        ("run(A) -> <<A:32,A:32,A:32,A:32,A:32,A:32,A:32>>.", []),
        ("run(A) -> <<A:32,A:32,A:32,A:32,A:32,A:16>>.", []),
        ("run(A) -> <<A:32,A:32,A:32,A:32,A:32,A:32/little>>.", []),
        ("run(A) -> <<A:32,A:32,A:32,A:32,A:32,(A+1):32>>.", []),
        ("run(A) -> <<(bit_size(A)):32>>.", ["erlang:bit_size/1"]),
        ("run(A) -> <<(byte_size(A)):32/little>>.", [ByteSize]),
        ("run(A) -> <<(byte_size({A})):32>>.", [ByteSize]),
        ("run(X) when X > 0.5 -> pos; run(_) -> other.", []),
        ("-dialyzer({no_improper_lists,run/1}).\nrun(X) -> X.", []),
        ("run({B,P}) -> binary:matches(B,P).", ["binary:matches/2"]),
        ("run(T) -> beam_types:decode_ext(T).", ["beam_types:decode_ext/1"]),
        ("run(X) -> maps:size(X,X).", [K.MapSizeCall]),
        ("run(D) when (true orelse fail) and (element(2,D) >= D) -> high; run(_) -> low.", []),
        ("run(X) -> [begin B = atom_to_binary(A,latin1), [byte_size(B),B] end || A <:- X].", [AtomBinary,ByteSize]),
        ("run(X) -> [begin B = atom_to_binary(A,utf8), [byte_size(A),B] end || A <:- X].", [AtomBinary,ByteSize]),
        ("run(X) -> [begin B = atom_to_binary(A,utf8), [byte_size(B),A] end || A <:- X].", [AtomBinary,ByteSize]),
        (Size, ["maps:size/1"]),
        (Header, []),
        (AsType, []),
        // A declared import still requires a generated owner in the catalog.
        (AsType, [Encode]),
        (AsList, []),
        (Find, []),
        (Serialize, [])
    ];
}
