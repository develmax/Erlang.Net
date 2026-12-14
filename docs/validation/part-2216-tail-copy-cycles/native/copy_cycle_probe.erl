-module(copy_cycle_probe).
-export([rotate/4, unpack/1, pass/4, identity/3, pair/2]).
rotate(A,B,C,D) when is_list(D) -> join(A,B,C,D);
rotate(A,B,C,D) -> join(B,C,D,[{tag,A},{old,true}]).
join(A,B,C,D) -> {A,B,C,D}.
unpack(Ps) -> dict:to_list(lists:foldl(fun({K,V},D) -> dict:append(K,V,D) end,dict:new(),Ps)).
pass(A,B,C,D) -> pack(node(), A,B,C,D).
pack(N,A,B,C,D) -> {N,A,B,C,D}.
identity(A,B,C) -> join(self(),A,B,C).
pair(A,B) -> join(node(),A,B,A).
