-module(mailbox_maps).
-export([run/0]).
run() -> scan(plain,[]).
scan(Mode,Items) ->
    receive
        finish ->
            case application:get_env(probe) of
                {ok,_} -> replay(Items);
                _ -> ignored
            end,
            erlang:unlink(erlang:whereis(init)),
            done;
        {event,#{data:=#{attr:=#{kind:=event,name:=N}}}=Obj} when N =/= skip ->
            scan(Mode,store(Items,Obj));
        {event,#{value:=_,data:=#{stamp:=_}}=Obj} ->
            Next=handle(Mode,Obj),
            scan(Next,store(Items,Obj));
        _ -> scan(Mode,Items)
    end.
handle(M,X) -> put(handled,{M,X}),changed.
store(L,X) -> put(added,[X|L]),[X|L].
replay(L) -> put(replayed,L).
