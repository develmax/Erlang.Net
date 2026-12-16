-module(tagged_bits).
-export([run/1]).
run({wrap, Kind, First, Second, More}) ->
    Code = case Kind of
               a -> 7;
               b -> 8;
               c -> 10
           end,
    [<<Code:8>>,First,1,Second,2,[[K,1,V] || {K,V} <- More]];
run({with_tail,N,T}) when N =< 255 ->
    [<<9:8,N:8>>,T];
run({number,N}) when N =< 255 ->
    <<7:8,N:8>>;
run({converted,K,V,_}) ->
    I = convert(K),
    [<<23:8,I:8>>,V,1];
run({items,Pairs}) ->
    [<<11:8>>,[[K,1,V] || {K,V} <- Pairs]].
convert(Key) ->
    case Key of
        red -> 1;
        blue -> 2;
        green -> 3;
        I when is_integer(I), I >= 0, I =< 255 -> I
    end.
