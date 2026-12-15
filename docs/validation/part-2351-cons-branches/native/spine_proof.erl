-module(spine_proof).
-export([wrap/1,open/1,marked/1,unknown/1,fold/1]).
wrap(L) ->
    case L of
        [_] = S -> choose(S);
        _ -> other
    end.
choose([0]) -> [];
choose([_] = S) -> S.
open([0]) -> [];
open([_] = S) -> S.
marked(L) -> [{X,true} || X <- lists:droplast(L)].
unknown(L) -> [{X,true} || X <- L].
fold(L) -> result(lists:foldl(fun(X,A) -> [X|A] end, [], L)).
result([ok|_]) -> ok;
result([_|_] = R) -> {ok, lists:reverse(R)}.
