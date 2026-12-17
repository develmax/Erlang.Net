-module(constructed_values).
-export([state/1,send/2,again/2,copy/1]).
state(Name) ->
    finish({session,Name,off,dict:new(),queue:new(),sets:new(),maps:new()}).
finish(State) -> State.
send(Pid,S) ->
    case sets:to_list(S) of
        [] -> ok;
        V -> relay(Pid,{ready,self(),V})
    end.
relay(Pid,Msg) -> Pid ! Msg.
again(Pid,S) ->
    case sets:to_list(S) of
        [] -> ok;
        V -> erlang:put(previous,V), relay(Pid,{again,self(),V})
    end.
copy(Name) ->
    finish({state,Name,queue:new(),dict:new(),Name,sets:new()}).
