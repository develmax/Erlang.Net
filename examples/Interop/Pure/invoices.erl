-module(invoices).
-export([swap/3, even/1, double_all/1, doubled/1, lines/2, total/1, factorial/1, cartesian/3, flatten/1]).

lines(Orders, Rates) ->
    [line(Region, Q, P, Rate)
     || #{paid := true, region := Region, quantity := Q, price := P} <- Orders,
        Q > 0, P > 0,
        {Currency, Rate} <- Rates, Currency =:= Region, Rate > 0].

line(Region, Q, P, Rate) ->
    #{region => Region, amount => amount(Q, P) * Rate}.

amount(Q, P) -> Q * P.

total(Lines) -> sum(Lines, 0).
sum([], A) -> A;
sum([#{amount := Value} | Rest], A) -> sum(Rest, A + Value).

factorial(0) -> 1;
factorial(N) when N > 0 -> N * factorial(N - 1).

cartesian(Xs, Ys, Zs) ->
    [{X, Y, Z} || X <- Xs, Y <- Ys, X < Y, Z <- Zs, Z > Y].

flatten(Groups) -> [X || Group <- Groups, X <- Group].

double_all([]) -> [];
double_all([H | T]) -> [twice(H) | double_all(T)].

doubled(Values) -> lists:map(fun twice/1, Values).
twice(Value) -> Value * 2.

swap(0, X, Y) -> {X, Y};
swap(N, X, Y) when N > 0 -> swap(N - 1, Y, X).

even(0) -> true;
even(N) when N > 0 -> odd(N - 1).
odd(0) -> false;
odd(N) when N > 0 -> even(N - 1).
