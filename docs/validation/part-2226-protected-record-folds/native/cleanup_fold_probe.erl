-module(cleanup_fold_probe).
-export([run/2]).
-record(bag,{items,seen}).
run(K,#bag{items=Items}=S) ->
    Rows=fetch(rows,K),
    A=prepare(K,S#bag{items=lists:delete(K,Items)}),
    try
        lists:foldl(fun(Row,Bag) -> process_row(Row,Bag) end,A,Rows)
    after
        erlang:put(cleanup,{done,K})
    end.
fetch(rows,K) -> erlang:get(K).
prepare(K,#bag{}=S) -> erlang:put(prepared,K),S.
process_row(fail,_) -> erlang:error(row_failure);
process_row(X,#bag{seen=Old}=S) -> S#bag{seen=[X|Old]}.
