-module(dispatch_cycles).
-export([run/2,route/3,dynamic/3,delayed/2,closure/2]).
run(internal,X) -> erlang:abs(X);
run(M,X) -> M:abs(X).
route(internal,A,B) -> lists:append(A,B);
route(M,A,B) -> M:append(A,B).
dynamic(M,F,A) -> M:F(A).
delayed(M,A) -> M:abs(erlang:hd(A)).
closure(M,A) -> fun() -> M:abs(A) end.
