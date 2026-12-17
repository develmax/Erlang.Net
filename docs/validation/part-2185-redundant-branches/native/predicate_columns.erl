-module(predicate_columns).
-export([present/1,known/1,check/2,fetch/1,opposite/1,ordered/1,guarded/1,request/1,mark/1]).
present(X) ->
    case ?MODULE:fetch(X) of
        {yes,0} -> true;
        _ -> false
    end.
known(X) ->
    case ?MODULE:fetch(X) of
        "yes" -> true;
        _ -> false
    end.
check(X,K) ->
    case ?MODULE:fetch(X) of
        K -> true;
        _ -> false
    end.
fetch(X) -> put(seen,[X|get(seen)]), X.
opposite(X) ->
    case ?MODULE:fetch(X) of
        {yes,0} -> false;
        _ -> true
    end.
ordered(X) ->
    case ?MODULE:fetch(X) of
        {yes,0} -> ?MODULE:mark(true);
        _ -> false
    end.
guarded(X) ->
    case ?MODULE:fetch(X) of
        {yes,V} when is_integer(V) -> true;
        _ -> false
    end.
request(Key) ->
    case process_info(self(),Key) of
        {status,running} -> true;
        _ -> false
    end.
mark(X) -> put(flag,yes), X.
