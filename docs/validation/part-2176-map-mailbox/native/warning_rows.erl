-module(warning_rows).
-export([route/2, dispatch/3, choose/0, cap/0, apply_cap/1, fetch/3, cutoff/2, metadata/1, accept/4, rebound/1]).
route(red,push) -> red;
route(red,pull) -> erase_red;
route(blue,push) -> blue_push;
route(blue,pull) -> blue_pull;
route(_,Tag) -> Tag.

dispatch(active,K,V) ->
    case ?MODULE:choose() of
        skip -> {K,V};
        T -> {route(T,K),combine(T,V)}
    end;
dispatch(_,K,V) -> {K,V}.
choose() -> get(dispatch_mode).
combine(T,V) -> {T,V}.

fetch(_,_,_) -> get(depth_setting).
cap() ->
    case ?MODULE:fetch(group,cap,none) of
        N when is_integer(N) -> max(4,N);
        none -> none
    end.
apply_cap(V) ->
    case cap() of
        none -> V;
        N -> ?MODULE:cutoff(V,N)
    end.
cutoff(V,N) -> {V,N}.

kind(broken) -> invalid;
kind(V) -> is_list(V).
metadata(X) ->
    {L,R} = case kind(X) of
        true -> {X,[]};
        false -> {default,[X]}
    end,
    Info = #{value=>X,source=>recorded},
    ?MODULE:accept(event,L,R,#{payload=>Info,context=>[X]}).
accept(T,L,R,Map) -> {T,L,R,Map}.
rebound(X) ->
    {L,L} = case kind(X) of
        true -> {X,[]};
        false -> {default,[X]}
    end,
    Info = #{value=>X,source=>recorded},
    ?MODULE:accept(event,L,L,#{payload=>Info,context=>[X]}).