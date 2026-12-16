-module(threshold_options).
-export([open_mode/1, lookup_slot/0, change_mode/1, mode/1]).
-record(slot,{peer,code}).

mode(quiet) -> 0;
mode(small) -> 0;
mode(wide) -> 12;
mode([]) -> 0;
mode(L) when is_list(L) ->
    case lists:member(wide,L) of
        true -> 12;
        false -> 0
    end;
mode(I) when is_integer(I) -> I.

lookup_slot() ->
    case get(slot_key) of
        undefined -> erlang:error({missing,slot});
        S = #slot{} -> S
    end.

change_mode(M) ->
    Value = mode(M),
    apply_mode(Value).

apply_mode(V) when is_integer(V) ->
    case lookup_slot() of
        #slot{code=Prev} when Prev =:= V -> steady;
        Origin = #slot{peer=P,code=Prev} ->
            if
                Prev >= 12, V >= 12 -> ok;
                Prev < 12, V < 12 -> ok;
                true -> edge(V bsr 2)
            end,
            put(slot_key,Origin#slot{code=V}),
            notify(P,V),
            changed
    end.
edge(N) -> put(crossed,N).
notify(P,V) -> put(notified,{P,V,get(slot_key)}).

open_mode(Opts) when is_list(Opts) ->
    M = proplists:get_value(mode,Opts,0),
    Flag = proplists:get_value(enabled,Opts,false),
    V = mode(M),
    #slot{} = prepare(Flag andalso V =:= 0),
    apply_mode(V),
    finish().
prepare(Condition) ->
    put(prepared,Condition),
    get(preparation).
finish() -> ready.
