-module(spawn_wait).
-export([run/4,init/1,open/1,fetch/1,apply_one/2]).
run(A,B,C,initial) ->
    S=self(),
    spawn(fun() -> init(S) end),
    receive {ready,Key} -> ok end,
    run(A,B,C,Key);
run(_,stop,_,Key) ->
    finish(Key),
    ok;
run(_,Action,_,Key) ->
    {ok,Value}=spawn_wait:apply_one(Key,Action),
    Value.
init(Owner) ->
    process_flag(trap_exit,true),
    Opts=[{enabled,true},{add,{name,first},fun first/1},
          {add,{name,second},fun second/1},{max,3}],
    {ok,State}=spawn_wait:open(Opts),
    Token=spawn_wait:fetch(State),
    Owner ! {ready,Token},
    receive {finish,State,closed} -> ok end.
first(X) -> {first,X}.
second(X) -> {second,X}.
open([{enabled,true},{add,{name,first},A},{add,{name,second},B},{max,3}]) ->
    {ok,{A(a),B(b)}}.
fetch(State) -> {self(),State}.
finish({Pid,State}) -> Pid ! {finish,State,closed}.
apply_one(_,bad) -> invalid;
apply_one({Pid,State},go) -> Pid ! {finish,State,closed},{ok,State}.
