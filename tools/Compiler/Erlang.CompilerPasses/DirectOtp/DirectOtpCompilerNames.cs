using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;

internal static class DirectOtpCompilerNames
{
    internal const string Internal = "erts_internal";
    internal const string Iterator = "mc_iterator";
    internal const string Refill = "mc_refill";
    internal const string IterationEnd = "none";
    internal const string Maybe = "maybe";
    internal const string MaybeMatch = "maybe_match";
    internal const string Else = "else";
    internal const string MapRemove = "maps:remove/2";
    internal const string MapFold = "maps:fold/3";
    internal const string ListFold = "lists:foldl/3";
    internal const string MapListFold = "lists:mapfoldl/3";
    internal const string LambdaSuffix = "-fun-";
    internal const string StrictGenerator = "generate_strict";
    internal const string ProjectionMiddle = "/1-";
    internal const string Remove = "--";
    internal const string RemoveCall = "erlang:--/2";
    internal const string RecordTest = "is_record";
    internal const string RecordCall = "erlang:is_record/3";
    internal const string Unequal = "/=";
    internal const string UnequalCall = "erlang:/=/2";
    internal const string BooleanGuard = "is_boolean";
    internal const string BitstringGuard = "is_bitstring";
    internal const string BitstringCall = "erlang:is_bitstring/1";
    internal const string FunctionGuard = "is_function";
    internal const string FunctionCall = "erlang:is_function/1";
    internal const string TupleGuard = "is_tuple";
    internal const string TupleCall = "erlang:is_tuple/1";
    internal const string NumberGuard = "is_number";
    internal const string NumberCall = "erlang:is_number/1";
    internal const string MapSize = "map_size";
    internal const string MapSizeCall = "erlang:map_size/1";
    internal const string MapGuard = "is_map";
    internal const string MapCall = "erlang:is_map/1";
    internal const string HeadCall = "erlang:hd/1";

    internal static bool Library(string module) => module is "ordsets" or "sofs" or "erts_internal" or "queue"
        or DirectOtpAssemblerNames.BinaryModule or DirectOtpCallTypeNames.Internal or DirectOtpUtilityNames.Rand or DirectOtpUtilityNames.Unicode;

    internal static bool Intrinsic(string key) => key is RecordCall or UnequalCall or MapCall
        or C.BooleanCall or MapSizeCall or BitstringCall or FunctionCall or TupleCall or NumberCall or DirectOtpManagerNames.RemainderCall;

    internal static bool Comparison(string key) => key is S.LessCall or C.AtLeastCall or C.AtMostCall;

    internal static bool Allowed(string key) => key is DirectOtpLibraryNames.MapIterate or DirectOtpLibraryNames.MapRefill
        or C.BooleanCall or HeadCall or RemoveCall or MapSizeCall or "erlang:tuple_size/1"
        or "erlang:list_to_tuple/1" or "erlang:tuple_to_list/1" or "erlang:bit_size/1" or "erlang:float/1"
        or "erlang:fun_info/2" or "erlang:min/2" or "erlang:max/2" or "erlang:ceil/1" or "erlang:floor/1"
        or "erl_bifs:is_pure/3" or "erts_internal:cmp_term/2"
        or "lists:keysearch/3" or ListFold or MapListFold or "lists:usort/1" or "lists:sort/1" or "lists:append/1"
        or "lists:member/2" or "maps:keys/1" or MapRemove or MapFold or "maps:from_list/1"
        or "maps:to_list/1" or "maps:find/2" or "ordsets:from_list/1" or "ordsets:subtract/2" or "ordsets:union/2"
        or "ordsets:intersection/2" or "ordsets:is_element/2" or "ordsets:add_element/2" or "ordsets:size/1"
        or "queue:in/2" or "queue:new/0" or "queue:out/1"
        or "sets:add_element/2" or "sets:del_element/2" or "sets:from_list/1" or "sets:is_element/2"
        or "sets:new/0" or "sets:union/2" or "sofs:rel2fam/1" or "sofs:relation/1" or "sofs:to_external/1";
}
