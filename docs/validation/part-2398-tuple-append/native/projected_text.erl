-module(projected_text).
-export([format/1]).
format(N) when is_integer(N) ->
    R = N rem 10,
    D = N div 10,
    {{A,B,C},{J,K,L}} = parse(source(D)),
    erlang:put(result,
        integer_to_list(A) ++ "-" ++
        next(B,1) ++ "-" ++
        next(C,2) ++ " " ++
        next(J,3) ++ ":" ++
        next(K,4) ++ ":" ++
        next(L,5) ++ "." ++
        next(R,6) ++ "!").
source(D) -> put(divided,D),get(input).
parse(T) -> put(seen,T),T.
next(X,N) -> put(step,N),integer_to_list(X).
