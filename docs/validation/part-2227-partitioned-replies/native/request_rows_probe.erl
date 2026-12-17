-module(request_rows_probe).
-export([process/3,transition/2,inspect/1,dispatch/3,prepare/3,pair/2]).
-record(box,{id,tag}).
process({take,Key},{Id,_},S) ->
    R={Key,Id},
    {ok,done,try dispatch(take,R,S) after erlang:put(cleaned,R) end};
process({peek,Key},{Id,_}=Who,S) ->
    Next=transition(Id,S),
    case inspect(Key) of
        [_|_]=Values -> {ok,Values,Next};
        [] -> {later,dispatch(Key,Who,Next)}
    end;
process({listen,Key,Rest},{Id,_},S) ->
    {ok,inspect(Key),dispatch(Key,[Id|Rest],transition(Id,S))};
process({store,Flag,Key},{Id,_},S) ->
    R={Key,Id},
    Next=prepare(Flag,R,S),
    {Result,New}=pair(Flag,R),
    {ok,Result,dispatch(store,New andalso R,if New -> transition(Id,Next); true -> Next end)};
process(read,_,S) -> {ok,S,S};
process(size,_,#box{id=I}=S) -> {ok,inspect(I),S};
process(_,_,S) -> {ok,unknown,S}.
transition(Id,S) -> {Id,S}.
inspect(X) -> X.
dispatch(take,_,fail) -> error(failed);
dispatch(Tag,Arg,S) -> {Tag,Arg,S}.
prepare(Flag,R,S) -> {Flag,R,S}.
pair(Flag,R) -> {R,Flag}.
