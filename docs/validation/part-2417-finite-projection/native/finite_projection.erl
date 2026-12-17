-module(finite_projection).
-export([run/3,open/3]).
-record(row,{key,data}).
run(A,B,R=#row{}) when B==brief; B==long -> choose(A,B,R).
choose(target,brief,_) -> "";
choose(target,long,#row{data=D}=R) ->
    io_lib:format("~p ~p ~p",[D,first(R),last(R)]);
choose(_,_,R) ->
    T = wrap(6,show(R),63),
    io_lib:format("~p",[T]).
open(target,brief,_) -> "";
open(target,long,#row{data=D}=R) ->
    io_lib:format("~p ~p ~p",[D,first(R),last(R)]);
open(_,_,R) ->
    T = wrap(6,show(R),63),
    io_lib:format("~p",[T]).
first(R) -> element(2,R).
last(R) -> element(3,R).
show(R) -> R.
wrap(A,B,C) -> {A,B,C}.
