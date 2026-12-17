-module(continuation_rows).
-export([read/3,write/4,find/3,resume/3,close/1,inspect/1,inspect_list/1,merge/2,end_item/1]).
-record(box,{name,storage=none,extra}).
read(_K,_N,#box{storage=none}) -> none;
read(K,N,#box{storage=T}) ->
    case ets:lookup(T,{K,N}) of
        [] -> none;
        [{_Key,V}] -> V
    end.
write(K,N,V,#box{storage=none}=S) ->
    T=ets:new(storage,[set,public]),
    write(K,N,V,S#box{storage=T});
write(K,N,V,#box{storage=T}=S) ->
    ets:insert(T,{{K,N},V}),
    S.
find([D|Ds],N,Default) ->
    X=filename:join(D,N),
    case ?MODULE:inspect(X) of
        {yes,{entry,_,accept,_}} -> X;
        _ -> find(Ds,N,Default)
    end;
find([],_N,Default) -> Default.
inspect(X) -> case X of "ok/file" -> {yes,{entry,x,accept,y}}; _ -> no end.
resume(F,G,S) ->
    case ?MODULE:inspect_list(S) of
        [{_X,done}|_] -> G(S);
        [{A,B,C}|Rest] -> apply_state(F,G,A,C,B,Rest,S)
    end.
apply_state(F,G,A,C,B,Rest,S) -> {F,G,A,C,B,Rest,S}.
close(S) ->
    Items=?MODULE:inspect_list(S),
    case Items of
        [{_X,done}|Rest] -> ?MODULE:merge(Rest,S);
        [{_A,_B,C}|Rest] ->
            closed=?MODULE:end_item(C),
            ?MODULE:merge(Rest,S)
    end.
inspect_list(X) -> X.
merge(X,S) -> {next,X,S}.
end_item(X) -> X.
