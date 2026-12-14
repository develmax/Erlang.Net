-module(fold_branch_probe).
-export([update/3,check/2]).
-record(state, {id, entries, seen}).
update(_,false,S) -> S;
update(Op,{_,_}=Pair,#state{entries=D}=S) ->
    S#state{entries=maps:fold(fun(K,V,A) -> action(Op,Pair,K,V,A) end,D,D)}.
action(Op,Pair,K,V,A) -> maps:put(K,{Op,Pair,V},A).
check(K,#state{seen=Set}=S) ->
    case sets:is_element(K,Set) of
        false ->
            erlang:put(observed,K),
            S#state{seen=sets:add_element(K,Set)};
        true -> S
    end.
