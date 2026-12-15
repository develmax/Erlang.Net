-module(deferred_calls).
-export([issue/2,revoke/2,dispatch/2,remove/2]).
issue(_,off=No) -> No;
issue(Ref,Ms) ->
    Message={Ref,wake},
    Token=erlang:send_after(Ms,self(),Message),
    {Token,Message}.
revoke(Pair,Time) ->
    Result=issue(Pair,Time),
    cancel(Result).
cancel(off=No) -> No;
cancel({Timer,Message}) ->
    clear(Message,erlang:cancel_timer(Timer)).
clear(Message,false) ->
    ok=receive Message -> ok after 20 -> missing end;
clear(_,_) -> ok.
dispatch({sync,P},R) -> gen_server:reply(P,R);
dispatch(async,_) -> done.
remove(Key,Queue) -> walk(Key,queue:new(),Queue).
walk(Key,Front,Queue) ->
    {{value,Item},Back}=queue:out(Queue),
    step(Key,Item,Front,Back).
step(Key,{Key,_},Front,Back) ->
    queue:join(Front,Back);
step(Key,Item,Front,Back) ->
    walk(Key,queue:in(Item,Front),Back).
