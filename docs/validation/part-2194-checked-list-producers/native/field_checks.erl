-module(field_checks).
-export([guarded/2, plain/2, clear/1, use/2, revise/2, either/2, both/2, repeated/2]).
-record(row,{one,two,three,four}).
guarded(#row{two=S},{A,B,_}=Key) when is_atom(A),is_atom(B) -> pair(S,Key).
plain(S,{A,B,_}=Key) when is_atom(A),is_atom(B) -> pair(S,Key);
plain(S,I) when is_integer(I) -> pair(S,I).
repeated(#row{one=S},{A,A,_}=Key) when is_atom(A),is_atom(A) -> pair(S,Key).
clear(#row{one=A,two=B,three=C,four=D}) ->
    true=check(C),
    true=check(A),
    true=check(B),
    true=check(D),
    complete.
use(Row,Expect) ->
    same=compare(Expect,Row#row.two),
    Row.
revise(#row{one=A,three=B}=R,K) ->
    R#row{one=pair(A,K),three=pair(B,K)}.
either(#row{one=A,three=B},K) -> flag(A,K) orelse flag(B,K).
both(#row{one=A,three=B},K) -> flag(A,K) andalso flag(B,K).
pair(X,Y) -> {X,Y}.
flag(fail,X) -> erlang:error(X);
flag(X,_) -> X.
compare(X,X) -> same;
compare(A,B) -> {A,B}.
check(X) -> X.
