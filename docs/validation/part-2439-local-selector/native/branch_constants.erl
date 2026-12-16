-module(branch_constants).
-export([run/2,mixed/3,open/3,escape/0,lookup/1,relay/3]).
run(K,V) -> select(K,V,forever).
select(K,V,Limit) ->
    case resolve(K) of
        {ok,P} -> branch_constants:relay(P,V,Limit);
        Error -> Error
    end.
mixed(K,V,true) -> alternate(K,V,forever);
mixed(K,V,false) -> alternate(K,V,now).
alternate(K,V,Limit) ->
    case resolve(K) of
        {ok,P} -> branch_constants:relay(P,V,Limit);
        Error -> Error
    end.
open(K,V,Limit) ->
    case resolve(K) of
        {ok,P} -> branch_constants:relay(P,V,Limit);
        Error -> Error
    end.
escape() -> fun alternate/3.
resolve(K) -> branch_constants:lookup(K).
lookup(fail) -> missing;
lookup(K) -> {ok,K}.
relay(P,V,L) -> {P,V,L}.
