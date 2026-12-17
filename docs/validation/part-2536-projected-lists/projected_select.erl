-module(projected_select).
-export([pair/2,plain/3,shape/2,step/2,same/2]).
pair(F,{alpha=K,V}) -> lists:foldl(F,one,[K,V]);
pair(F,{beta=K,V}) -> lists:foldl(F,one,[K,V]);
pair(F,{delta=K,V}) -> lists:foldl(F,two,[K,V]);
pair(_,T) -> reject({bad,T}).
plain(F,alpha=K,V) -> lists:foldl(F,one,[K,V]);
plain(F,beta=K,V) -> lists:foldl(F,one,[K,V]);
plain(F,delta=K,V) -> lists:foldl(F,two,[K,V]);
plain(_,K,V) -> reject({bad,{K,V}}).
shape(F,{short,A,B}) -> lists:foldl(F,one,[A,B]);
shape(F,{long,A,B,C}) -> lists:foldl(F,two,[A,B,C]);
shape(_,T) -> reject({bad,T}).
step(_,[]) -> done;
step(F,[H|T]) when is_list(H) ->
    lists:foldl(F,zero,[H]), step(F,T);
step(_,T) -> reject({bad,T}).
same(F,{A,A}) -> lists:foldl(F,zero,[A,A]);
same(_,T) -> reject({bad,T}).
reject(E) -> E.
