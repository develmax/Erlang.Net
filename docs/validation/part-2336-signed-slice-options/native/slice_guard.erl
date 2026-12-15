-module(slice_guard).
-export([take/3]).
-compile({inline,[fail/2,reject/1]}).
take(B,N,L) when not is_binary(B); not is_integer(N); not is_integer(L) ->
    reject([B,N,L]);
take(B,N,0) when N >= 0, N =< byte_size(B) -> [];
take(B,N,L) when L < 0 ->
    try take(B,N+L,-L)
    catch error:R -> fail(R,[B,N,L]) end;
take(B,N,L) when L > 0 ->
    try binary_to_list(B,N+1,N+L)
    catch error:R -> fail(R,[B,N,L]) end;
take(B,N,L) -> reject([B,N,L]).
fail(R,Args) -> erlang:error(R,Args,[{error_info,#{module => erl_stdlib_errors}}]).
reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
