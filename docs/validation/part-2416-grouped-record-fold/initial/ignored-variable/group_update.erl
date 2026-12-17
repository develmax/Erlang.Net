-module(group_update).
-export([run/3]).
-record(store,{ver,entries=[],mode}).
run(Key,[{A,{B,Arg}}|Tail],Store=#store{entries=Rows}) ->
    case decode(Arg,[]) of
        {value,Data} ->
            Old=proplists:get_value(Key,Rows,[]),
            Next=[{Key,[{A,{B,Data}}|Old]}|proplists:delete(Key,Rows)],
            run(Key,Tail,Store#store{entries=Next});
        Failure -> Failure
    end;
run(_Unused,[],State) -> {done,State}.
decode([Item|Items],Acc) -> decode(Items,[Item|Acc]);
decode([],Acc) -> {value,lists:reverse(Acc)};
decode(Other,_) -> {unknown,Other}.
