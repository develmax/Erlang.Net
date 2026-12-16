-module(keyed_lists).
-export([insert/2,add/4]).
insert({K,_}=T,Acc) -> integrate(lists:keyfind(K,1,Acc),T,Acc).
integrate({K,L},{K,R},Acc) -> lists:keyreplace(K,1,Acc,{K,L++R});
integrate(false,T,Acc) -> [T|Acc].
add(K,_,{present,{K,_}},Acc) -> Acc;
add(K,V,_,Acc) ->
    case lists:keyfind(K,1,Acc) of
        {K,Old} -> lists:keyreplace(K,1,Acc,{K,V++Old});
        false -> [{K,V}|Acc]
    end.
