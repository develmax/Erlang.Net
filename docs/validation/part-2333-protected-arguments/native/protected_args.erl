-module(protected_args).
-export([one/1,spread/2,extend/3,even/1,mode/2,other/1]).
-compile({inline,[fail/2,reject/1]}).
one(B) ->
    try binary_to_list(B)
    catch error:R -> fail(R,[B]) end.
spread(B,{A,N}) ->
    try slice(B,A,N)
    catch error:R -> fail(R,[B,{A,N}]) end;
spread(B,P) -> reject([B,P]).
slice(B,A,N) -> binary:part(B,A,N).
extend(A,B,C) ->
    try update(A,B,C,[])
    catch error:R -> fail(R,[A,B,C]) end.
update(A,B,C,D) -> binary:replace(A,B,C,D).
even(B) when byte_size(B) rem 2 =:= 0 ->
    try first(B) catch error:badarg -> reject([B]) end;
even(B) -> reject([B]).
first(B) -> binary:first(B).
mode(B,up) when is_binary(B) -> apply_mode(B,7);
mode(B,down) when is_binary(B) -> apply_mode(B,2);
mode(B,M) -> fail(badarg,[B,M]).
apply_mode(B,K) -> {B,K}.
other(B) ->
    try binary_to_list(B)
    catch error:R -> fail(R,[other,B]) end.
fail(R,Args) -> erlang:error(R,Args,[{error_info,#{module => erl_stdlib_errors}}]).
reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
