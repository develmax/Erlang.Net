-module(map_owner).
-record(handle,{id,data}).
-export([read/1,release/1,pass/1]).
read(#handle{data=D}) ->
    #{who:=P}=D,
    case self() of
        P -> D;
        _ -> error(owner)
    end.
release(H) -> cancel(read(H)).
cancel(#{status:=none}) -> ok;
cancel(#{status:=Key}) -> _=erlang:put(Key,cancelled), done.
pass(#{status:=none}) -> ok;
pass(#{status:=Key}) -> _=erlang:put(Key,cancelled), done.
