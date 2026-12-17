-module(saved_arguments).
-export([run/3,event/2,init/1,other/1,accept/3]).
run(M,_,S) ->
    accept(S,"new ~p",[M]),
    {reply,ok,S}.
event({signal,_,normal},S) -> {next,S};
event({signal,_,stop},S) -> {next,S};
event({signal,_,deleted},S) -> {next,S};
event(M,S) ->
    accept(S,"msg ~p",[M]),
    {next,S}.
accept(S,F,L) -> put(last,{S,F,L}).
init(A) ->
    Value = lists:reverse(A),
    store(Value,"value"),
    Value.
other(A) ->
    Value = lists:reverse(A),
    store("key",Value),
    Value.
store(K,V) -> put(K,V).
