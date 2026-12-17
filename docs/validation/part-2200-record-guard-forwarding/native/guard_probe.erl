-module(guard_probe).
-export([expand/2,forward/2,unwrap/1,observe/4,finish/2,accept/3]).
-record(data,{slot,flag}).
expand(R,K) when is_record(R,data), is_atom(K) -> ?MODULE:accept(prefix,R,K).
forward(P,R) when is_pid(P), is_record(R,data) -> ?MODULE:finish(P,R).
unwrap(R) when is_record(R,data) -> unwrap(R#data.slot);
unwrap(X) ->
    ?MODULE:observe(9,test,origin,[{line,p}, {key,X}]),
    ?MODULE:finish(X,[ok]).
observe(9,test,origin,[{line,p},{key,X}]) -> put(seen,X).
finish(A,B) -> {A,B}.
accept(T,R,K) -> {T,R,K}.
