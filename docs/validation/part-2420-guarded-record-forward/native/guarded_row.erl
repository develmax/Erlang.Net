-module(guarded_row).
-export([run/5]).
-record(row,{enabled,id,kind}).
-record(cfg,{items,mode}).
run(T,R=#row{},B,K,C) -> route(T,R,B,K,C).
route(T,#row{enabled=off,kind=A}=R,B,K,#cfg{mode=M}=C) when M==long; M==brief ->
    forward(R,K,C,A,B,T);
route(_,#row{enabled=off,kind=A}=R,B,K,C) ->
    case query(R,K,C) of
        {ignore,_,_} -> ok;
        {Type,Dest,Fd} ->
            Str=if Type==key, Dest==primary -> "first"; true -> "second" end,
            pack(Fd,Str,[convert(A,Type,B)])
    end;
route(T,#row{kind=A}=R,B,K,C0) ->
    C=C0#cfg{mode=long},
    forward(R,K,C,A,B,T).
query(_,K,C) -> case C of [] -> {ignore,primary,none}; [_] -> {K,primary,f}; _ -> {K,other,f} end.
convert(A,T,B) -> {A,T,B}.
pack(Fd,Str,List) -> {Fd,Str,List}.
forward(R,K,C,A,B,T) -> {R,K,C,A,B,T}.
