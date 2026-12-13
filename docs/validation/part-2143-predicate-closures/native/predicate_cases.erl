-module(predicate_cases).
-compile(inline).
-export([scan/2,check/2,choose/4,open/4,pick/2,run/2]).
scan(K,L) -> lists:any(fun({pair,A,B})->check(K,A) orelse check(K,B) end,L).
check(X,X)->true;
check(_,_) ->false.
run(K,L)->lists:any(fun({pair,A,B})->pick(K,A) orelse pick(K,B) end,L).
pick(_,X)->X.
choose(T,H,none,R)->
 case proplists:get_value(mode,T,first) of
  first->io_lib:format("~p ~p",[R,H]);
  second->io_lib:format("~w ~w",[R,H])
 end;
choose(T,H,U,R)->
 case proplists:get_value(mode,T,first) of
  first->io_lib:format("~p ~p ~p",[R,U,H]);
  second->io_lib:format("~w ~w ~w",[R,U,H])
 end.
open(T,H,U,R)->
 case proplists:get_value(mode,T,first) of
  first when U=:=H->io_lib:format("~p ~p",[R,H]);
  second->io_lib:format("~w ~w",[R,H])
 end.
