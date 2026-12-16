-module(atom_schedule).
-export([choose/3, pick/2, decode/3, guard/2, bind/2]).
choose(A,B,first) -> erlang:append_element(A,B);
choose(A,B,other) -> erlang:insert_element(1,A,B);
choose(A,B,third) -> erlang:append_element(A,B);
choose(_,_,_) -> erlang:error(badarg).
pick(alpha,X) -> local(alpha,X);
pick(beta,_) -> <<0,0,0,0>>;
pick(gamma,X) -> local(gamma,X);
pick(Key,X) -> local(X,Key).
local(A,B) -> {A,B}.
decode(read,f,<<0,0,0,0>>) -> 0;
decode(read,f,<<0,0,0,1>>) -> 1;
decode(write,f,0) -> <<0,0,0,0>>;
decode(write,f,1) -> <<0,0,0,1>>;
decode(_,_,_) -> erlang:error(badarg).
guard(a,X) when is_atom(X) -> local(a,X);
guard(c,X) -> local(c,X);
guard(b,_) -> no;
guard(Key,X) -> local(X,Key).
bind(first,{A,A}) -> A;
bind(second,{_,B}) -> B;
bind(other,X) -> X.
