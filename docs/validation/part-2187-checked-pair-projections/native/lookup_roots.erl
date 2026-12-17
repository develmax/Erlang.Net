-module(lookup_roots).
-export([lookup/2,recorded/2,discard/2,consume/1,get_row/1,step/2,write/1,project/1,source/2,pair/2,check/1]).
-record(meta,{number,id}).
lookup(_,X) -> X.
recorded(K,X) ->
    case ?MODULE:lookup(K,X) of
        {found,V} ->
            Info = check(K),
            pair(V,Info#meta.number);
        absent -> absent
    end.
discard(K,X) ->
    case ?MODULE:lookup(K,X) of
        {found,V} -> ?MODULE:consume({K,V});
        absent -> ignored
    end.
check(bad) -> wrong;
check(Key) -> #meta{number=Key}.
consume(X) -> put(result,X),X.
pair(A,B) -> {A,B}.
get_row(Key) ->
    case ?MODULE:project({item,Key}) of
        [{_,_,V}] -> {out,V};
        _ -> missing
    end.
project({item,Key}) -> Key.
step(Key,Value) ->
    case ?MODULE:source({input,Key},Value) of
        Result when Result < 17 -> small;
        Result -> ?MODULE:write({output,Key,Result rem 13})
    end.
source(_,Value) -> Value.
write(V) -> put(written,V),V.
