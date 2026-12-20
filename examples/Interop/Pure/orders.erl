-module(orders).
-export([safe/1, right/2, rank/1, diagonal/1, balance/2, paid/1, amounts/2, prices/1, revenue/3, identity/1, without/2, pairs/1]).

paid(Orders) ->
    lists:filter(fun(#{paid := true}) -> true; (_) -> false end, Orders).

amounts(Orders, Minimum) ->
    [Q * P || #{paid := true, quantity := Q, price := P} <- Orders,
              Q >= Minimum, P > 0].

prices(Orders) ->
    lists:map(fun(#{region := "EU", price := P}) when P > 0 -> P;
                 (#{price := P}) when P > 0 -> P + 1;
                 (_) -> 0
              end, Orders).

revenue(Orders, Minimum, Seed) ->
    lists:foldl(fun(Amount, Total) -> Total + Amount end, Seed,
        lists:map(fun(#{quantity := Q, price := P}) -> Q * P end,
            lists:filter(fun(#{paid := true, quantity := Q, price := P})
                               when Q >= Minimum, P > 0 -> true;
                            (_) -> false
                         end, Orders))).

identity(Items) -> [Item || Item <- Items].
without(Items, Excluded) -> [Item || Item <- Items, Item =/= Excluded].
pairs(Items) -> [{A, B} || {A, B} <- Items, A rem 2 =:= 0, B > A].

rank(Orders) ->
    [case Order of
         #{paid := false} -> 0;
         #{quantity := Q} when Q > 5 -> 2;
         _ -> 1
     end || Order <- Orders].

diagonal(Pairs) -> [X || {X, X} <- Pairs].

balance(Values, Seed) ->
    lists:foldl(fun(0, _) -> 0;
                   (X, Acc) -> Acc - X
                end, Seed, Values).

safe(Items) ->
    lists:filter(fun(X) when 100 div X > 5 -> true; (_) -> false end, Items).

right(Items, Seed) -> lists:foldr(fun(X, A) -> X - A end, Seed, Items).
