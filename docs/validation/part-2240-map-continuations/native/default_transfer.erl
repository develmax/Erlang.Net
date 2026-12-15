-module(default_transfer).
-export([pass/2,split/2,combine/2,convert/1,pack/2]).
-record(fields, {x,y}).
pass(D,M) ->
    Max = maps:get(bound,M,4),
    X = ?MODULE:combine(D,Max),
    finish(simple,X,M).
split(D,M) ->
    Max = maps:get(bound,M,4),
    case iolist_size(D) of
        N when N > Max ->
            X = ?MODULE:combine(?MODULE:convert(D), Max),
            finish(big,X,M);
        _ -> finish(small,D,M)
    end.
pack(#fields{x=A,y=B},M) -> finish(packed, <<A,B:16>>,M).
combine(D,N) -> {D,N}.
convert(D) -> iolist_to_binary(D).
finish(Tag,Data,M) -> {Tag,Data,M}.
