-module(call_boolean).
-export([member/2,has_key/2,opaque/1,checked/1,keep/2,filtered/2]).
member(L,X) -> not lists:member(X,L).
has_key(K,L) -> not lists:keymember(K,1,L).
filtered(Items,Keys) -> lists:filter(fun(X) -> not lists:member(X,Keys) end, Items).
checked(X) -> not known(X).
known(on) -> true;
known(_) -> false.
opaque(X) -> not unknown(X).
unknown(on) -> true;
unknown(_) -> undecided.
keep(A,B) -> not lists:keyfind(A,1,B).
