-module(message_intervals).
-export([named/0, nested/2, echo/2, reverse/2, retained/2, swap/2, const/1]).
named() -> interval_receiver ! {self(),read}, result().
nested(K,V) -> interval_receiver ! {self(),store,{K,V}}, result().
echo(P,V) -> P ! {self(),V}.
reverse(V,P) -> P ! {value,V}, ok.
retained(P,V) -> P ! {value,V}, after_send(V).
swap(P,V) -> P ! {P,V}, result().
const(P) -> P ! {self(),{command,[3]}}.
result() -> done.
after_send(V) -> {after_send,V}.
