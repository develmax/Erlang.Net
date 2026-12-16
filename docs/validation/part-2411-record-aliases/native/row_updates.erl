-module(row_updates).
-export([run/2,unsafe/2]).
-record(info,{state=idle,owner=undefined,spare,code=zero}).
-record(hit,{key,name,code}).
run(X,empty) -> assign(X,#info{});
run(X,{ok,Info=#info{}}) -> assign(X,Info).
assign(X,#info{owner=undefined}=R) -> forward(R#info{owner=X});
assign(_,R) -> forward(R).
unsafe(X,#info{owner=undefined}=R) -> keep(R#info{owner=X});
unsafe(_,R) -> keep(R).
keep(R) -> R.
forward(#info{owner=Id,code=zero}=R) ->
    case ets:lookup(row_updates,Id) of
        [#hit{name=Name,code=Code}] -> R#info{spare=Name,code=Code};
        [] -> R
    end;
forward(R) -> R.
