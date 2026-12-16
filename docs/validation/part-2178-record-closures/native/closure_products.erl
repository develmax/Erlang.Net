-module(closure_products).
-export([run/1, open/1]).
-record(task,{level,produce,check}).
run(X) ->
    Rows=[#task{level=1,produce=fun() -> {first,X} end,check=fun(V) -> put(first,V) end},
          #task{level=2,produce=fun() -> {second,X} end,check=fun(V) -> put(second,V) end}],
    done=fold(Rows),
    ?MODULE:open(end_of_work).
fold([]) -> done;
fold([#task{produce=Make,check=Check}|Tail]) ->
    Check(Make()),
    fold(Tail).
open(X) -> X.
