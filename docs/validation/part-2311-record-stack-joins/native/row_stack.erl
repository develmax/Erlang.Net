-module(row_stack).
-record(row,{key,kind,items}).
-export([fold/3,deliver/2]).
fold(#row{kind=T,key=K}=R,Acc,_Sink) when T==done;T==open ->
    dict:update(K,fun(Old)->[R|Old] end,[R],Acc);
fold(#row{kind=start,key=K,items=L}=R,Acc,Sink) ->
    Mark=read(L),
    {Value,Next}=case dict:find(K,Acc) of
        {ok,[#row{kind=done}=D,#row{kind=open}=O|Tail]} ->
            OL=O#row.items,
            C=read(OL),
            U=O#row{items=OL++[{after_key,Mark}]},
            DL=D#row.items,
            V=D#row{items=DL++[{before_key,C}]},
            row_stack:deliver(Sink,U),
            row_stack:deliver(Sink,V),
            {C,dict:store(K,Tail,Acc)};
        {ok,[#row{kind=open}=O|Tail]} ->
            OL=O#row.items,
            C=read(OL),
            U=O#row{items=OL++[{after_key,Mark}]},
            row_stack:deliver(Sink,U),
            {C,dict:store(K,Tail,Acc)};
        {ok,[#row{kind=done}=D|Tail]} ->
            C=fallback(L),
            DL=D#row.items,
            V=D#row{items=DL++[{before_key,C}]},
            row_stack:deliver(Sink,V),
            {C,dict:store(K,Tail,Acc)};
        _ -> {absent,Acc}
    end,
    A=R#row{items=L++[{result,Value}]},
    row_stack:deliver(Sink,A),
    Next;
fold(_,Acc,_) -> Acc.
read(L) -> proplists:get_value(key,L).
fallback(L) -> proplists:get_value(fallback,L).
deliver(Pid,Item) -> Pid ! Item.
