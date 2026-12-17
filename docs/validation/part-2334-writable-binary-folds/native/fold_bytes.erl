-module(fold_bytes).
-export([merge/2,external/3]).
-compile({inline,[reject/1]}).
merge([],S) when is_binary(S) -> <<>>;
merge([X],S) when is_binary(X), is_binary(S) -> X;
merge([X|Xs]=All,S) when is_binary(S) ->
    try
        Init = <<>>,
        build(Xs,S,<<Init/binary,X/binary>>)
    catch
        error:_ -> reject([All,S])
    end;
merge(L,S) -> reject([L,S]).
build([],_,Out) -> Out;
build([X|Xs],S,Out) -> build(Xs,S,<<Out/binary,S/binary,X/binary>>).
external([],_,Out) -> Out;
external([X|Xs],S,Out) -> external(Xs,S,<<Out/binary,S/binary,X/binary>>).
reject(Args) -> erlang:error(badarg,Args,[{error_info,#{module => erl_stdlib_errors}}]).
