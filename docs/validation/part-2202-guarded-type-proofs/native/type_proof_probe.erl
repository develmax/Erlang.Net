-module(type_proof_probe).
-export([valid/1, proper/2, only/1, route/2, any/1, mixed/2]).
valid(X) when is_boolean(X) -> [];
valid(_) -> invalid.
proper(X,Value) when is_list(X) ->
    try length(X) of
        _ -> Value
    catch
        error:badarg -> improper
    end;
proper(_,_) -> not_list.
check(X) -> proper(X,[]).
only(X) ->
    case check(X) of
        [] -> empty;
        Other -> Other
    end.
route(left,X) -> choose(fun() -> {left,X} end);
route(right,X) -> choose(fun() -> {right,X} end).
choose(F) -> case get(enabled) of true -> F(); false -> disabled end.
any(F) -> F().
mixed(left,X) -> uncertain(fun() -> X end);
mixed(right,X) -> uncertain(X).
uncertain(F) -> F().
