-module(cons_delivery_probe).
-export([run/2,open/3,keep/2,shadow/2]).
run(left,Rows) -> collect(add,Rows);
run(right,Rows) -> collect(remove,Rows).
collect(Op,Rows) ->
    lists:map(fun(Items) -> accepted(Items,Op) end,Rows).
accepted(Items,Op) -> [Item || Item <- Items, deliver(Item,Op,data)].
deliver([Pid|Rest],Op,Data) ->
    Pid ! {Rest,Op,Data},
    true;
deliver({_,_}=Pair,add,Data) ->
    erlang:put(Pair,[Data]),
    false.
open([Pid|Rest],Op,Data) ->
    Pid ! {Rest,Op,Data},
    true;
open({_,_}=Pair,add,Data) ->
    erlang:put(Pair,[Data]),
    false.
keep([Pid|Rest]=All,Msg) -> Pid ! {All,Rest,Msg}, true.
shadow(Op,Items) -> {Op,[K || {K,Op} <- Items, open(K,Op,item)]}.
