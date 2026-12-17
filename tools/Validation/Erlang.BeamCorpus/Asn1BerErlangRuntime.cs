// BER helpers adapted from OTP-29.1.1 lib/asn1/src/asn1rtt_ber.erl.
// Copyright Ericsson AB 2012-2026, Apache-2.0; see licenses/OTP-LICENSE.txt.
using System.Text;

internal sealed class Asn1BerErlangRuntime
{
    internal const string PublicApi = """

encoding_rule() -> ber.

maps() -> false.

bit_string_format() -> bitstring.

legacy_erlang_types() -> true.

encode(Type, Data) ->
try iolist_to_binary(element(1, encode_disp(Type, Data))) of
  Bytes ->
    {ok,Bytes}
  catch
    Class:Exception:Stk when Class =:= error; Class =:= exit ->
      case Exception of
        {error,{asn1,Reason}} ->
          {error,{asn1,{Reason,Stk}}};
        Reason ->
         {error,{asn1,{Reason,Stk}}}
      end
end.


decode(Type, Data) ->
try
   Result = decode_disp(Type, element(1, ber_decode_nif(Data))),
   {ok,Result}
  catch
    Class:Exception:Stk when Class =:= error; Class =:= exit ->
      case Exception of
        {error,{asn1,Reason}} ->
          {error,{asn1,{Reason,Stk}}};
        Reason ->
         {error,{asn1,{Reason,Stk}}}
      end
end.

""";

    internal const string Info = """
info() ->
   case ?MODULE:module_info(attributes) of
     Attributes when is_list(Attributes) ->
       case lists:keyfind(asn1_info, 1, Attributes) of
         {_,Info} when is_list(Info) ->
           Info;
         _ ->
           []
       end;
     _ ->
       []
   end.
""";

    // One identity per BER helper and arity. The fragment order is
    // asn1ct_rtt:code/0 order, independent of the order of first use.
    private enum Helper
    {
        BerDecodeNif,
        BerEncode,
        CollectParts,
        CollectPartsAcc,
        CollectPartsBit,
        DecodeBoolean,
        DecodeInteger,
        DecodeNull,
        DecodeRestrictedString,
        EncodeBoolean,
        EncodeIntegerValue,
        EncodeInteger,
        EncodeIntegerNeg,
        EncodeIntegerPos,
        EncodeLength,
        EncodeNull,
        EncodeRestrictedString,
        EncodeTaggedValue,
        EncodeTags,
        MatchAndCollect,
        MatchTags,
        MinimumOctetsAcc,
        MinimumOctets
    }

    private sealed record Fragment(Helper Function, Helper[] Dependencies, string Body);

    private static readonly Fragment[] Functions =
    [
        new(Helper.BerDecodeNif, [], """
ber_decode_nif(B) ->
    asn1rt_nif:decode_ber_tlv(B).
"""),
        new(
            Helper.BerEncode,
            [],
            """
ber_encode([Tlv]) ->
    ber_encode(Tlv);
ber_encode(Tlv) when is_binary(Tlv) ->
    Tlv;
ber_encode(Tlv) ->
    asn1rt_nif:encode_ber_tlv(Tlv).
"""
        ),
        new(Helper.CollectParts, [Helper.CollectPartsAcc], """
collect_parts(TlvList) ->
    collect_parts(TlvList, []).
"""),
        new(
            Helper.CollectPartsAcc,
            [Helper.CollectParts, Helper.CollectPartsBit],
            """
collect_parts([{_, L} | Rest], Acc) when is_list(L) ->
    collect_parts(Rest, [collect_parts(L) | Acc]);
collect_parts([{3, <<Unused,Bits/binary>>} | Rest], _Acc) ->
    collect_parts_bit(Rest, [Bits], Unused);
collect_parts([{_T, V} | Rest], Acc) ->
    collect_parts(Rest, [V | Acc]);
collect_parts([], Acc) ->
    list_to_binary(lists:reverse(Acc)).
"""
        ),
        new(
            Helper.CollectPartsBit,
            [Helper.CollectPartsBit],
            """
collect_parts_bit([{3, <<Unused,Bits/binary>>} | Rest], Acc, Uacc) ->
    collect_parts_bit(Rest, [Bits | Acc], Unused + Uacc);
collect_parts_bit([], Acc, Uacc) ->
    list_to_binary([Uacc | lists:reverse(Acc)]).
"""
        ),
        new(
            Helper.DecodeBoolean,
            [Helper.MatchTags],
            """
decode_boolean(Tlv, TagIn) ->
    Val = match_tags(Tlv, TagIn),
    case Val of
        <<0:8>> ->
            false;
        <<_:8>> ->
            true;
        _ ->
            exit({error, {asn1, {decode_boolean, Val}}})
    end.
"""
        ),
        new(
            Helper.DecodeInteger,
            [Helper.MatchTags],
            """
decode_integer(Tlv, TagIn) ->
    Bin = match_tags(Tlv, TagIn),
    Len = byte_size(Bin),
    <<Int:Len/signed-unit:8>> = Bin,
    Int.
"""
        ),
        new(
            Helper.DecodeNull,
            [Helper.MatchTags],
            """
decode_null(Tlv, Tags) ->
    Val = match_tags(Tlv, Tags),
    case Val of
        <<>> ->
            'NULL';
        _ ->
            exit({error, {asn1, {decode_null, Val}}})
    end.
"""
        ),
        new(
            Helper.DecodeRestrictedString,
            [Helper.MatchAndCollect],
            """
decode_restricted_string(Tlv, TagsIn) ->
    match_and_collect(Tlv, TagsIn).
"""
        ),
        new(
            Helper.EncodeBoolean,
            [Helper.EncodeTags],
            """
encode_boolean(true, TagIn) ->
    encode_tags(TagIn, [255], 1);
encode_boolean(false, TagIn) ->
    encode_tags(TagIn, [0], 1);
encode_boolean(X, _) ->
    exit({error, {asn1, {encode_boolean, X}}}).
"""
        ),
        new(
            Helper.EncodeIntegerValue,
            [Helper.EncodeIntegerNeg, Helper.EncodeIntegerPos],
            """
encode_integer(Val) ->
    Bytes =
        if
            Val >= 0 ->
                encode_integer_pos(Val, []);
            true ->
                encode_integer_neg(Val, [])
        end,
    {Bytes, length(Bytes)}.
"""
        ),
        new(
            Helper.EncodeInteger,
            [Helper.EncodeTaggedValue, Helper.EncodeIntegerValue],
            """
encode_integer(Val, Tag) when is_integer(Val) ->
    encode_tags(Tag, encode_integer(Val));
encode_integer(Val, _Tag) ->
    exit({error, {asn1, {encode_integer, Val}}}).
"""
        ),
        new(
            Helper.EncodeIntegerNeg,
            [],
            """
encode_integer_neg(-1, [B1 | _T] = L) when B1 > 127 ->
    L;
encode_integer_neg(N, Acc) ->
    encode_integer_neg(N bsr 8, [N band 255 | Acc]).
"""
        ),
        new(
            Helper.EncodeIntegerPos,
            [],
            """
encode_integer_pos(0, [B | _Acc] = L) when B < 128 ->
    L;
encode_integer_pos(N, Acc) ->
    encode_integer_pos(N bsr 8, [N band 255 | Acc]).
"""
        ),
        new(
            Helper.EncodeLength,
            [Helper.MinimumOctets],
            """
encode_length(L) when L =< 127 ->
    {[L], 1};
encode_length(L) ->
    Oct = minimum_octets(L),
    Len = length(Oct),
    if
        Len =< 126 ->
            {[128 bor Len | Oct], Len + 1};
        true ->
            exit({error, {asn1, too_long_length_oct, Len}})
    end.
"""
        ),
        new(Helper.EncodeNull, [Helper.EncodeTags], """
encode_null(_Val, TagIn) ->
    encode_tags(TagIn, [], 0).
"""),
        new(
            Helper.EncodeRestrictedString,
            [Helper.EncodeTags],
            """
encode_restricted_string(OctetList, TagIn) when is_binary(OctetList) ->
    encode_tags(TagIn, OctetList, byte_size(OctetList));
encode_restricted_string(OctetList, TagIn) when is_list(OctetList) ->
    encode_tags(TagIn, OctetList, length(OctetList)).
"""
        ),
        new(
            Helper.EncodeTaggedValue,
            [Helper.EncodeTags],
            """
encode_tags(TagIn, {BytesSoFar, LenSoFar}) ->
    encode_tags(TagIn, BytesSoFar, LenSoFar).
"""
        ),
        new(
            Helper.EncodeTags,
            [Helper.EncodeLength],
            """
encode_tags([Tag | Trest], BytesSoFar, LenSoFar) ->
    {Bytes2, L2} = encode_length(LenSoFar),
    encode_tags(Trest,
                [Tag, Bytes2 | BytesSoFar],
                LenSoFar + byte_size(Tag) + L2);
encode_tags([], BytesSoFar, LenSoFar) ->
    {BytesSoFar, LenSoFar}.
"""
        ),
        new(
            Helper.MatchAndCollect,
            [Helper.MatchTags, Helper.CollectParts],
            """
match_and_collect(Tlv, TagsIn) ->
    Val = match_tags(Tlv, TagsIn),
    case Val of
        [_ | _] = PartList ->
            collect_parts(PartList);
        Bin when is_binary(Bin) ->
            Bin
    end.
"""
        ),
        new(
            Helper.MatchTags,
            [],
            """
match_tags({T, V}, [T]) ->
    V;
match_tags({T, V}, [T | Tt]) ->
    match_tags(V, Tt);
match_tags([{T, V}], [T | Tt]) ->
    match_tags(V, Tt);
match_tags([{T, _V} | _] = Vlist, [T]) ->
    Vlist;
match_tags(Tlv, []) ->
    Tlv;
match_tags({Tag, _V} = Tlv, [T | _Tt]) ->
    exit({error, {asn1, {wrong_tag, {{expected, T}, {got, Tag, Tlv}}}}}).
"""
        ),
        new(
            Helper.MinimumOctetsAcc,
            [],
            """
minimum_octets(0, Acc) ->
    Acc;
minimum_octets(Val, Acc) ->
    minimum_octets(Val bsr 8, [Val band 255 | Acc]).
"""
        ),
        new(Helper.MinimumOctets, [Helper.MinimumOctetsAcc], """
minimum_octets(Val) ->
    minimum_octets(Val, []).
""")
    ];

    private static readonly IReadOnlyDictionary<Helper, Fragment> ByFunction = Functions.ToDictionary(entry => entry.Function);
    private readonly HashSet<Helper> used = [Helper.BerDecodeNif];

    internal void Require(Asn1BerSchema.Type type)
    {
        switch (type.Kind)
        {
            case "integer":
                used.Add(Helper.EncodeInteger);
                used.Add(Helper.DecodeInteger);
                break;
            case "boolean":
                used.Add(Helper.EncodeBoolean);
                used.Add(Helper.DecodeBoolean);
                break;
            case "null":
                used.Add(Helper.EncodeNull);
                used.Add(Helper.DecodeNull);
                break;
            case "octets":
                used.Add(Helper.EncodeRestrictedString);
                used.Add(Helper.DecodeRestrictedString);
                break;
            case "enumerated":
                used.Add(Helper.EncodeTags);
                used.Add(Helper.DecodeInteger);
                break;
            case "sequence":
            case "collection":
            case "choice":
                used.Add(Helper.EncodeTags);
                used.Add(Helper.MatchTags);
                if (type.Kind == "choice" && type.Extensible)
                {
                    used.Add(Helper.BerEncode);
                }
                break;
        }
    }

    internal void WriteTo(StringBuilder source)
    {
        // asn1ct_func:pull_in_deps/2 and generate/1. Resolve the transitive
        // closure once, then emit each used helper in canonical order.
        var pending = new Stack<Helper>(used);
        while (pending.TryPop(out var current))
        {
            foreach (var dependency in ByFunction[current].Dependencies)
            {
                if (used.Add(dependency))
                {
                    pending.Push(dependency);
                }
            }
        }

        foreach (var fragment in Functions)
        {
            if (used.Contains(fragment.Function))
            {
                source.AppendLine().AppendLine(fragment.Body);
            }
        }
    }
}
