internal static class DirectOtpLibraryNames
{
    internal const string AsnGenerator = "asn1ct_eval_ext";
    internal const string AsnReleasePath = "lib/asn1-5.5.3/src/asn1ct_eval_ext.erl";
    internal const string AsnSourceDigest = "C2FDDFD1F6091B225AE4F6EADDA70B789927E9476A916EC960E6A64A2E6504AE";
    internal const string AsnNotice = "Copyright Ericsson AB 2012-2025. All Rights Reserved.";
    internal const string Removed = "removed";
    internal const string InlineSize = "inline_size";
    internal const string Inline = "inline";
    internal const string Fraction = "float";
    internal const string Any = "any";
    internal const string AnonymousSuffix = "-anonymous-";
    internal const string ClauseSuffix = "-inlined-0-";
    internal const string LengthCall = "erlang:length/1";
    internal const string FloatGuard = "is_float";
    internal const string FloatGuardCall = "erlang:is_float/1";
    internal const string LeftShift = "bsl";
    internal const string ExclusiveOr = "bxor";
    internal const string BitwiseNot = "bnot";
    internal const string IntegerDivision = "div";
    internal const string Abs = "abs";
    internal const string ShiftCall = "erlang:bsr/2";
    internal const string AndCall = "erlang:band/2";
    internal const string NotCall = "erlang:bnot/1";
    internal const string AddCall = "erlang:+/2";
    internal const string AbsoluteCall = "erlang:abs/1";
    internal const string Comprehension = "mc";
    internal const string MapGenerator = "m_generate";
    internal const string MapBuild = "maps:from_list/1";
    internal const string MapIterate = "erts_internal:mc_iterator/1";
    internal const string MapRefill = "erts_internal:mc_refill/1";

    internal static bool Library(string module) => module is "cerl" or "erl_anno" or "math" or "sets";

    internal static bool Optimized(string key) => key is "erlang:+/2" or "erlang:-/1" or "erlang:*/2"
        or "erlang:bnot/1" or "erlang:++/2" or "erlang:div/2";

    internal static bool Allowed(string key) => key is "erlang:is_process_alive/1" or LengthCall
        or "erlang:max/2" or "erlang:min/2" or "erlang:bsl/2" or "erlang:bxor/2"
        or "lists:any/2" or "lists:delete/2" or "lists:filter/2" or "lists:foldl/3"
        or "lists:foreach/2" or "lists:keyfind/3" or "lists:max/1" or "lists:min/1" or "lists:suffix/2"
        or "cerl:get_ann/1" or "cerl:abstract/1" or "cerl:ann_c_primop/3" or "cerl:ann_make_list/2"
        or "erl_anno:new/1" or "math:sqrt/1" or "sets:add_element/2" or "sets:from_list/1"
        or "sets:is_element/2" or "sets:new/0" or "sets:to_list/1" or "sets:union/2";
}
