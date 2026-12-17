-module(nested_predicate).
-export([exclude/2,keys/2,contains/3,opaque/2]).
exclude(Items,Keys) -> lists:filter(fun({X,_}) -> not lists:member(X,Keys) end,Items).
keys(Items,Keys) -> lists:filter(fun({X,_}) -> not lists:keymember(X,1,Keys) end,Items).
contains(A,B,Keys) -> not lists:member({A,B},Keys).
opaque(A,Keys) -> not lists:keyfind(element(1,A),1,Keys).
