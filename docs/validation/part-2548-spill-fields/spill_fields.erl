-module(spill_fields).
-export([run/1]).
-record(state,{b,unused,extra,c,batch,pad,a}).
run(S) when is_record(S,state) -> update(S).
update(#state{batch=Batch,b=B,c=C,a=A}=S) ->
    Rows = [row(C,B,A,Item) || Item <- Batch],
    S#state{batch=Rows}.
row(A,B,C,X) -> {A,B,C,X}.
