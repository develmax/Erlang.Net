-module(guarded_rows).
-export([run/1]).
run([V | [H|_] = Rest]) when is_tuple(H) ->
    7 == V orelse erlang:error({wrong, {V,7}}),
    {{data,Rest},fallback};
run({key,K}=T) -> {T,K};
run(X) ->
    case scan([X]) of
        true -> {{key,X},X};
        false -> {X,fallback}
    end.
scan([skip|_]) -> false;
scan([_|T]) -> scan(T);
scan([]) -> true.
