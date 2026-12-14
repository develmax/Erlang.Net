-module(unproven_probe).
-export([run/3,lookup/5]).
-record(values,{setting,extra}).
-record(box,{items}).
run(A,B,R) ->
    _ = catch R#box.items,
    invoke(A,B,R).
invoke(_,none,_) -> unused;
invoke(A,B,#box{items=#values{extra={Item,_},setting=Setting}}) ->
    {Key,Payload}=case B of
        {failed,Reason} -> {notify,Reason};
        _ -> {check,B}
    end,
    F=?MODULE:lookup(fast,Key,Setting,alt,1),
    try erlang:fun_info(F,arity) of
        {arity,2} -> catch F(A,Payload);
        {arity,3} -> catch F(A,Item,Payload);
        _ -> skipped
    catch
        _:_ -> rejected
    end.
lookup(_,Key,F,_,_) -> put(key,Key), F.
