-module(key_columns).
-export([read/1, pair/1]).
read(X) -> case X of "ax" -> a; "ay" -> b; "b" -> c; "" -> d end.
pair(X) ->
    [A,B]=X,
    case A of
        1 -> case B of 1 -> a; 2 -> b end;
        2 -> case B of 1 -> z end
    end.
