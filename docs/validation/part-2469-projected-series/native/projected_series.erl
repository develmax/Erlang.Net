-module(projected_series).
-export([run/1, field/1]).
run(X) ->
    case X of
        L when is_list(L) -> L;
        {A,B} -> lists:reverse([A, mark, B]);
        {A,B,C} -> lists:reverse([field(A), left, field(B), right, field(C)]);
        {A,B,C,D} -> lists:reverse([field(D),field(C),field(B),field(A)])
    end.
field(V) ->
    put(seen,[V|get(seen)]),
    case V of stop -> error(stopped); _ -> {ok,V} end.
