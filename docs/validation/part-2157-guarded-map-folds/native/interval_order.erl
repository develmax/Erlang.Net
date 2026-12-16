-module(interval_order).
-export([one/1,pick/1,overlap/1]).
one(V) when 3 =< V andalso V =< 9 -> true;
one(_) -> false.
pick(V) when 10 =< V andalso V =< 20 -> true;
pick(V) when V >= 30 andalso 40 >= V -> true;
pick(V) when 1 =< V andalso V =< 5 -> true;
pick(_) -> false.
overlap(V) when 10 =< V andalso V =< 20 -> true;
overlap(V) when V >= 30 andalso 40 >= V -> true;
overlap(V) when 1 =< V andalso V =< 50 -> true;
overlap(_) -> false.
