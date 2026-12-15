-module(return_fields).
-export([get/2]).
-record(settings,{a,b,c,tag=0,d}).
get(Input,#settings{a=A,b=B,c=C,d=D}) ->
    #settings{a=proplists:get_value(a,Input,A),
              b=proplists:get_value(b,Input,B),
              c=proplists:get_value(c,Input,C),
              d=resolve(Input,D)}.
resolve([],D) -> D;
resolve([{d,V}|_],_) when V =< 0 -> false;
resolve([{d,V}|_],_) -> V;
resolve([_|T],D) -> resolve(T,D).
