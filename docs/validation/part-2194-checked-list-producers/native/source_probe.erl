-module(source_probe).
-export([read/2,kind/1,value/2,check/1]).
read(T,K) ->
    S = [{allowed,[{is,K}],other}],
    L = [begin {A,B}=V, {Name,A,B} end || {Name,V} <- ?MODULE:value(T,S)],
    case L =:= [] of true -> missing; false -> {found,L} end.
value(T,[{allowed,[{is,key}],other}]) -> T.
kind(X) ->
    case ?MODULE:check(X) of
        true ->
            case ?MODULE:check(a) of
                true -> alpha;
                false -> case ?MODULE:check(b) of true -> beta; false -> gamma end
            end;
        false -> absent
    end.
check(a) -> false;
check(b) -> get(flag);
check(X) -> X.
