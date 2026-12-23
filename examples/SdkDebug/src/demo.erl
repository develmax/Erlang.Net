-module(demo).
-export([main/1]).

main(Args) ->
    Base = 40,
    Order = {order, Base, [2, 3]},
    Total = price:add(Order),
    {Total, Args}.
