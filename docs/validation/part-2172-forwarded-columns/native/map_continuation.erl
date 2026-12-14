-module(map_continuation).
-export([process/2, guarded/2]).
process(Arg,Items) ->
    case is_map_key(a,Arg) andalso lists:all(fun(X)->is_integer(X) end, Items) of
        true -> [X+1 || X <- Items];
        false -> [Y || {ok,Y} <- Items]
    end.
guarded(Arg,Items) when is_map_key(a,Arg) -> [V || {ok,V} <- Items];
guarded(_,_) -> none.
